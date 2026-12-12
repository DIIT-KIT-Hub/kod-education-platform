using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Makes every <c>2fa+jwt</c> token single-use (review I1), for every server at once (the master database,
/// <see cref="TwoFactorRedemption"/>). A request that checks a second factor first holds the token for
/// <see cref="Lease"/> (<see cref="HoldAsync"/>: one atomic upsert, so of parallel requests of one pending sign-in only one
/// holds it while the lease lasts); the sign-in it completes redeems the token as the pending sign-in ends
/// (<see cref="RedeemAsync"/>, called by <see cref="Authentication.TwoFactorJwtHandler"/> before the session is issued),
/// and a redeemed token is never accepted again; a wrong code gives the hold back (<see cref="ReleaseAsync"/>). Each
/// operation uses a context of its own. The hold only orders the requests: a request slower than the lease may be
/// overtaken by another that holds the token after it, so the redemption alone decides which of them completes the
/// sign-in — the other one issues no session and is told there is no pending sign-in
/// (<see cref="PendingSignInTakenException"/>, review R1-Q05) — and the count of wrong codes is the account's,
/// reserved atomically whoever holds the token (<c>AccountLockout</c>).
/// </summary>
/// <param name="scopeFactory">Creates scopes for the database context.</param>
/// <param name="jwt">The token options (the clock skew a token is still accepted within).</param>
/// <param name="timeProvider">The clock.</param>
public sealed class TwoFactorRedemptions(IServiceScopeFactory scopeFactory, IOptions<JwtOptions> jwt, TimeProvider timeProvider)
{
    /// <summary>
    /// How long a hold lasts. A request that never gives it back (a crash) keeps the user waiting this long at most; one
    /// still at work after it (a slow database) holds the token no more, and another request may hold it meanwhile
    /// (review R1-Q05: the comment said only a crash outlived the lease).
    /// </summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The key of the request item that marks a request holding its token to complete the sign-in.
    /// </summary>
    private static readonly object RequiredKey = new();

    /// <summary>
    /// Marks the request as the one that completes its pending sign-in: ending the pending sign-in must then redeem the
    /// token, or the request fails with <see cref="PendingSignInTakenException"/> before a session is issued.
    /// </summary>
    /// <param name="context">The request.</param>
    public static void Require(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Items[RequiredKey] = true;
    }

    /// <summary>
    /// Whether the request completes its pending sign-in (<see cref="Require"/>).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The result.</returns>
    public static bool IsRequired(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.ContainsKey(RequiredKey);
    }

    /// <summary>
    /// Holds a token while a request checks a code.
    /// </summary>
    /// <param name="tokenId">The token's <c>jti</c>.</param>
    /// <param name="expiresAt">The token's expiry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether this request holds it.</returns>
    public async Task<TwoFactorHold> HoldAsync(string tokenId, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(tokenId);
        var now = timeProvider.GetUtcNow();
        var heldUntil = now + Lease;
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var states = await db.Database.SqlQuery<int>($"""
            WITH hold AS (
                INSERT INTO two_factor_redemptions AS r (token_id, expires_at, held_until, redeemed_at)
                VALUES ({tokenId}, {expiresAt}, {heldUntil}, NULL)
                ON CONFLICT (token_id) DO UPDATE SET held_until = EXCLUDED.held_until
                WHERE r.redeemed_at IS NULL AND r.held_until <= {now}
                RETURNING 0 AS state)
            SELECT state AS "Value" FROM hold
            UNION ALL
            SELECT CASE WHEN r.redeemed_at IS NULL THEN 1 ELSE 2 END FROM two_factor_redemptions AS r
            WHERE r.token_id = {tokenId} AND NOT EXISTS (SELECT 1 FROM hold)
            """).ToListAsync(cancellationToken);

        // No row at all: a parallel request holds it under a commit this statement's snapshot does not see.
        return states.Count == 0 ? TwoFactorHold.Busy : (TwoFactorHold)states[0];
    }

    /// <summary>
    /// Gives a hold back (the code was wrong): the next try of the same pending sign-in may hold the token at once.
    /// </summary>
    /// <param name="tokenId">The token's <c>jti</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ReleaseAsync(string tokenId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<TwoFactorRedemption>()
            .Where(r => r.TokenId == tokenId && r.RedeemedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(static r => r.HeldUntil, now), cancellationToken);
    }

    /// <summary>
    /// Redeems a token: from now on it is refused everywhere.
    /// </summary>
    /// <param name="tokenId">The token's <c>jti</c>.</param>
    /// <param name="expiresAt">The token's expiry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when this call redeemed it; <see langword="false"/> when it was redeemed before.</returns>
    public async Task<bool> RedeemAsync(string tokenId, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(tokenId);
        var now = timeProvider.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var redeemed = await db.Database.SqlQuery<int>($"""
            WITH redeemed AS (
                INSERT INTO two_factor_redemptions AS r (token_id, expires_at, held_until, redeemed_at)
                VALUES ({tokenId}, {expiresAt}, {now}, {now})
                ON CONFLICT (token_id) DO UPDATE SET redeemed_at = EXCLUDED.redeemed_at, held_until = EXCLUDED.held_until
                WHERE r.redeemed_at IS NULL
                RETURNING 1 AS one)
            SELECT count(*)::int AS "Value" FROM redeemed
            """).ToListAsync(cancellationToken);
        return redeemed.Count > 0 && redeemed[0] > 0;
    }

    /// <summary>
    /// Whether a token already completed a sign-in.
    /// </summary>
    /// <param name="tokenId">The token's <c>jti</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<bool> IsRedeemedAsync(string tokenId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<TwoFactorRedemption>()
            .AnyAsync(r => r.TokenId == tokenId && r.RedeemedAt != null, cancellationToken);
    }

    /// <summary>
    /// Deletes the rows of expired tokens (an expired token is refused by its lifetime anyway).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deleted rows.</returns>
    public async Task<int> CleanAsync(CancellationToken cancellationToken)
    {
        // The validation tolerates the clock skew: the row stays as much longer than the token.
        var cutoff = timeProvider.GetUtcNow() - jwt.Value.ClockSkew;
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<TwoFactorRedemption>()
            .Where(r => r.ExpiresAt <= cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}

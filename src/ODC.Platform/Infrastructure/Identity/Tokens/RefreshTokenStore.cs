using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Refresh token rotation with replay detection (RFC 9700 §2.2.2, §4.14.2): every refresh invalidates the presented token
/// and issues the next generation; an invalidated generation coming back revokes the whole family. Families also end on
/// sign-out, after the idle timeout or the absolute lifetime, and when the user's security stamp changes. Each operation
/// uses its own database context, so the context of the request stays untouched.
/// </summary>
/// <param name="scopeFactory">Creates scopes for the database context.</param>
/// <param name="dataProtection">Protects the family keys at rest.</param>
/// <param name="lifetime">The sign-in lifetime.</param>
/// <param name="jwt">The token options (reuse interval).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class RefreshTokenStore(
    IServiceScopeFactory scopeFactory,
    IDataProtectionProvider dataProtection,
    IOptions<SessionLifetimeOptions> lifetime,
    IOptions<JwtOptions> jwt,
    TimeProvider timeProvider,
    ILogger<RefreshTokenStore> logger)
{
    /// <summary>
    /// Protects the family keys.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector("ODC.Authentication.RefreshTokenFamily.v1");

    /// <summary>
    /// Starts a refresh token family for a completed sign-in, only while the account still has the security stamp the
    /// sign-in was made under, is active and has a password (review R1-Z01). The account's row is locked (<c>FOR
    /// SHARE</c>) from that check to the commit, so an administrator's reset, block or "end all sessions" comes either
    /// before it — then no session begins — or after it, and its new stamp ends the family like any other.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="securityStamp">The security stamp the sign-in was made under.</param>
    /// <param name="authenticationMethod">The authentication method (RFC 8176).</param>
    /// <param name="isPersistent">Whether the sign-in survives closing the browser.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sign-in and its first refresh token, or <see langword="null"/> when the account changed meanwhile.</returns>
    public async Task<RefreshResult?> CreateAsync(
        Guid userId,
        string securityStamp,
        string? authenticationMethod,
        bool isPersistent,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var now = Truncate(timeProvider.GetUtcNow());
        var key = RefreshToken.NewKey();
        try
        {
            var family = new RefreshTokenFamily(userId, _protector.Protect(key), securityStamp, authenticationMethod, isPersistent, now, ExpiresAt(now, now), ipAddress, userAgent);
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var created = await ModelRules.InTransactionAsync(
                db,
                async ct =>
                {
                    db.ChangeTracker.Clear();
                    var standing = await db.Database
                        .SqlQuery<int>($"SELECT 1 AS \"Value\" FROM users WHERE id = {userId} AND security_stamp = {securityStamp} AND is_active AND password_hash IS NOT NULL FOR SHARE")
                        .ToListAsync(ct);
                    if (standing.Count == 0)
                    {
                        return false;
                    }

                    db.RefreshTokenFamilies.Add(family);
                    await db.SaveChangesAsync(ct);
                    return true;
                },
                cancellationToken);
            return created ? Refreshed(family, RefreshToken.Format(key, family.Id, family.Generation)) : null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Uses a refresh token. The current generation is rotated; the previous one, within the reuse interval after the
    /// rotation, gets the current token without another rotation (requests sent in parallel); any other authentic but
    /// invalidated generation revokes the family.
    /// </summary>
    /// <param name="token">The refresh token from the cookie.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<RefreshResult> RefreshAsync(string token, string? ipAddress, CancellationToken cancellationToken)
    {
        if (!RefreshToken.TryParse(token, out var familyId, out var generation))
        {
            return new RefreshResult(RefreshStatus.Invalid);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var family = await db.RefreshTokenFamilies.FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || TryUnprotect(family.ProtectedKey) is not { } key)
        {
            return new RefreshResult(RefreshStatus.Invalid);
        }

        try
        {
            // Without a valid MAC the token was not issued by this server: reject it without touching the family.
            if (!RefreshToken.Verify(token, key))
            {
                return new RefreshResult(RefreshStatus.Invalid);
            }

            var now = timeProvider.GetUtcNow();
            if (family.ExpiresAt <= now)
            {
                await DeleteAsync(db, family, cancellationToken);
                return new RefreshResult(RefreshStatus.Invalid, family.UserId);
            }

            if (generation == family.Generation)
            {
                family.Rotate(now, ExpiresAt(family.CreatedAt, now), ipAddress);
                try
                {
                    // The generation is a concurrency token: of two parallel refreshes only one rotates.
                    await db.SaveChangesAsync(cancellationToken);
                    return Refreshed(family, RefreshToken.Format(key, family.Id, family.Generation));
                }
                catch (DbUpdateConcurrencyException)
                {
                    db.ChangeTracker.Clear();
                    family = await db.RefreshTokenFamilies.AsNoTracking().FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
                    if (family is null)
                    {
                        return new RefreshResult(RefreshStatus.Invalid);
                    }
                }
            }

            if (generation == family.Generation - 1 && family.RotatedAt + jwt.Value.RefreshTokenReuseInterval >= now)
            {
                return Refreshed(family, RefreshToken.Format(key, family.Id, family.Generation));
            }

            if (generation < family.Generation)
            {
                LogReuse(logger, family.Id, family.UserId, generation, family.Generation);
                db.ChangeTracker.Clear();
                await DeleteAsync(db, family, cancellationToken);
                return new RefreshResult(RefreshStatus.Reused, family.UserId);
            }

            return new RefreshResult(RefreshStatus.Invalid, family.UserId);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Continues a live family under the security stamp of the request's own change (the password was changed in this
    /// browser), so this sign-in goes on while the user's other families can no longer be refreshed. One conditional
    /// statement (review R1-Z01): the family must still be bound to the stamp the request was authenticated under — or be
    /// bound to the new one already, by the change itself in its own transaction (<c>AccountSaves.SaveOwnAsync</c>, review
    /// R1-A03) — and the account must be active with a password and have exactly the new stamp. An administrator's reset or
    /// "end all sessions" at any moment therefore ends the family: before the statement it refuses, after it the account's
    /// stamp is another one again, and no family is ever bound to a stamp an administrator set.
    /// </summary>
    /// <param name="familyId">The family of the current request.</param>
    /// <param name="userId">The user.</param>
    /// <param name="authenticatedStamp">The stamp the family was bound to when the request was authenticated.</param>
    /// <param name="securityStamp">The stamp of the account now: the same one, or the one this request set
    /// (<c>AccountSaves.OwnsStamp</c>); given for both, only a family bound to it already goes on.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sign-in and the expiry of its refresh token, or <see langword="null"/> when the sign-in no longer
    /// stands.</returns>
    public async Task<RefreshResult?> RebindAsync(Guid familyId, Guid userId, string authenticatedStamp, string securityStamp, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        var rebound = await db.RefreshTokenFamilies
            .Where(f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now && (f.SecurityStamp == authenticatedStamp || f.SecurityStamp == securityStamp)
                && db.Users.Any(u => u.Id == userId && u.IsActive && u.PasswordHash != null && u.SecurityStamp == securityStamp))
            .ExecuteUpdateAsync(s => s.SetProperty(static f => f.SecurityStamp, securityStamp), cancellationToken);
        return rebound > 0 && await db.RefreshTokenFamilies.AsNoTracking().FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken) is { } family
            ? Refreshed(family, token: null)
            : null;
    }

    /// <summary>
    /// Determines whether a sign-in is still alive (used by interactive circuits, which outlive their access token).
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="securityStamp">The user's current security stamp.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the family exists, has not expired and is bound to the current stamp.</returns>
    public async Task<bool> IsAliveAsync(Guid familyId, Guid userId, string? securityStamp, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        return await db.RefreshTokenFamilies.AnyAsync(
            f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now && f.SecurityStamp == securityStamp,
            cancellationToken);
    }

    /// <summary>
    /// Finds the security stamp of a sign-in that still stands: its family exists, has not expired and is bound to the account's current
    /// security stamp, and the account is active. A changing request checks it, so a revoked sign-in (sign-out elsewhere,
    /// a new password, a blocked account) cannot change anything with an access token it still holds; the stamp is what the
    /// request was authenticated under, which its own change may replace (<see cref="RebindAsync"/>, review R1-Z01).
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stamp, or <see langword="null"/> when the sign-in no longer stands.</returns>
    public async Task<string?> FindCurrentStampAsync(Guid familyId, Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        return await db.RefreshTokenFamilies.AsNoTracking()
            .Where(f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now
                && db.Users.Any(u => u.Id == userId && u.IsActive && u.SecurityStamp == f.SecurityStamp))
            .Select(static f => f.SecurityStamp)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Ends a sign-in (sign-out, or a new sign-in replacing it in the same browser).
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the family is gone.</returns>
    public async Task RevokeAsync(Guid familyId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        if (await db.RefreshTokenFamilies.FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken) is { } family)
        {
            await DeleteAsync(db, family, cancellationToken);
        }
    }

    /// <summary>
    /// Ends the sign-in of a refresh token, when the token is authentic (sign-out without a valid access token).
    /// </summary>
    /// <param name="token">The refresh token.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the family is gone.</returns>
    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        if (!RefreshToken.TryParse(token, out var familyId, out _))
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var family = await db.RefreshTokenFamilies.FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is not null && TryUnprotect(family.ProtectedKey) is { } key)
        {
            var authentic = RefreshToken.Verify(token, key);
            CryptographicOperations.ZeroMemory(key);
            if (authentic)
            {
                await DeleteAsync(db, family, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Builds a successful result.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <param name="token">The refresh token to keep, or <see langword="null"/> to keep the current cookie.</param>
    /// <returns>The result.</returns>
    private static RefreshResult Refreshed(RefreshTokenFamily family, string? token)
        => new(
            RefreshStatus.Refreshed,
            family.UserId,
            new SignInContext(family.Id, family.CreatedAt, family.AuthenticationMethod, family.IsPersistent),
            family.SecurityStamp,
            token,
            family.ExpiresAt);

    /// <summary>
    /// Truncates a moment to whole seconds, the resolution of JWT times.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The truncated moment.</returns>
    private static DateTimeOffset Truncate(DateTimeOffset moment) => DateTimeOffset.FromUnixTimeSeconds(moment.ToUnixTimeSeconds());

    /// <summary>
    /// Deletes a family; a parallel request may already have done it.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="family">The family.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the family is deleted.</returns>
    private static async Task DeleteAsync(MasterDbContext db, RefreshTokenFamily family, CancellationToken cancellationToken)
    {
        db.RefreshTokenFamilies.Remove(family);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Rotated or deleted by a parallel request: it is ended either way at the next attempt.
        }
    }

    /// <summary>
    /// Logs the reuse of an invalidated refresh token.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="presented">The presented generation.</param>
    /// <param name="current">The current generation.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Refresh token reuse: generation {Presented} of family {FamilyId} (user {UserId}) came back after generation {Current} was issued; the family was revoked")]
    private static partial void LogReuse(ILogger logger, Guid familyId, Guid userId, int presented, int current);

    /// <summary>
    /// Computes the idle expiration: the idle timeout from now, but never past the absolute lifetime.
    /// </summary>
    /// <param name="createdAt">The sign-in moment.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The expiration.</returns>
    private DateTimeOffset ExpiresAt(DateTimeOffset createdAt, DateTimeOffset now)
    {
        var idle = now + lifetime.Value.IdleTimeout;
        var absolute = createdAt + lifetime.Value.AbsoluteLifetime;
        return idle < absolute ? idle : absolute;
    }

    /// <summary>
    /// Decrypts a family key.
    /// </summary>
    /// <param name="protectedKey">The encrypted key.</param>
    /// <returns>The key, or <see langword="null"/> when the Data Protection keys changed.</returns>
    private byte[]? TryUnprotect(byte[] protectedKey)
    {
        try
        {
            return _protector.Unprotect(protectedKey);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

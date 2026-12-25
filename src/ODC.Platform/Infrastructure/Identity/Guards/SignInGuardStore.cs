using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Identity.Guards;

/// <summary>
/// The wrong passwords of addresses and known devices in the master database (<see cref="SignInGuard"/>), shared by every
/// server. An attempt is reserved before its password is hashed — counted and checked against the lock in one
/// <c>INSERT … ON CONFLICT DO UPDATE</c>, which PostgreSQL runs atomically per key — so parallel requests can never pass
/// the threshold together (review R1-T01); the right password takes its reservation back. Each operation uses a context
/// of its own, so the request's context stays untouched.
/// </summary>
/// <param name="scopeFactory">Creates scopes for the database context.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class SignInGuardStore(IServiceScopeFactory scopeFactory, TimeProvider timeProvider)
{
    /// <summary>
    /// What the keys of the codes of an enrolment begin with, before the account.
    /// </summary>
    private const string AuthenticatorCodePurpose = "odc-authenticator-code:";

    /// <summary>
    /// What the keys of the e-mails with those codes begin with, before the account.
    /// </summary>
    private const string AuthenticatorCodeMailPurpose = "odc-authenticator-code-mail:";

    /// <summary>
    /// The key of a typed address.
    /// </summary>
    /// <param name="normalizedEmail">The address as Identity normalizes it (<c>UserManager.NormalizeEmail</c>), so every
    /// spelling that finds the same account — the Kelvin sign for a <c>K</c>, a decomposed accent — counts together
    /// (review R1-T03).</param>
    /// <returns>The key.</returns>
    public static string AddressKey(string? normalizedEmail) => Hash("odc-sign-in-address:" + (normalizedEmail ?? string.Empty));

    /// <summary>
    /// The key of a known device.
    /// </summary>
    /// <param name="nonce">The device's nonce.</param>
    /// <returns>The key.</returns>
    public static string DeviceKey(string nonce) => Hash("odc-sign-in-device:" + nonce);

    /// <summary>
    /// The key of the guard of an account's codes confirming its address (review R1-Y03: a counter of its own, never the
    /// lockout of the sign-in's second factor).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <returns>The key.</returns>
    public static string EmailConfirmationKey(Guid userId) => Hash("odc-email-confirmation:" + userId.ToString("D"));

    /// <summary>
    /// The key of the proofs of one invitation to sign without an account.
    /// </summary>
    /// <param name="invitationId">The invitation.</param>
    /// <returns>The key.</returns>
    public static string ExternalProofKey(Guid invitationId) => Hash("odc-external-proof:" + invitationId.ToString("D"));

    /// <summary>
    /// The key of the guard of the codes that let an account connect an authenticator after a reset (audit AUTH-02): of one
    /// network, so a stranger who knows the password does not use up the owner's attempts (review SF-4), or of the account.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="source">The network of the client (<c>ClientAddress.SubscriberKey</c>), or <see langword="null"/> for the
    /// ceiling of the whole account.</param>
    /// <returns>The key.</returns>
    public static string AuthenticatorCodeKey(Guid userId, string? source) => AccountPart(AuthenticatorCodePurpose, userId) + SourcePart(source);

    /// <summary>
    /// The key of the budget of e-mails with such codes: whoever knows the password must not flood the owner's mailbox.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="source">The network of the client, or <see langword="null"/> for the ceiling of the whole account.</param>
    /// <returns>The key.</returns>
    public static string AuthenticatorCodeMailKey(Guid userId, string? source) => AccountPart(AuthenticatorCodeMailPurpose, userId) + SourcePart(source);

    /// <summary>
    /// The key of the addresses refused to an administrator because an account they may not see holds them (audit finding
    /// TEN-05): a day's budget per person.
    /// </summary>
    /// <param name="userId">The administrator.</param>
    /// <returns>The key.</returns>
    public static string ForeignAddressesKey(Guid userId) => Hash("odc-foreign-addresses:" + userId.ToString("D"));

    /// <summary>
    /// Reserves an attempt: counts it unless the key is locked, and locks the key when the count reaches the threshold.
    /// While the failures stay at the threshold every further one locks again and starts the window anew, so after a lock
    /// a guesser gets one try per lock, never a fresh allowance.
    /// </summary>
    /// <param name="key">The key (<see cref="AddressKey"/>, <see cref="DeviceKey"/>).</param>
    /// <param name="limits">The threshold, the window and the lock.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reservation: refused while the key is locked.</returns>
    public async Task<SignInGuardReservation> ReserveAsync(string key, SignInGuardLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        var now = Truncate(timeProvider.GetUtcNow());
        var windowEnd = now + limits.Window;
        var lockEnd = now + limits.Lockout;
        var threshold = limits.Threshold;

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var rows = await db.Database.SqlQuery<Outcome>($"""
            WITH attempt AS (
                INSERT INTO sign_in_guards AS g (key, failures, window_ends_at, locked_until)
                VALUES ({key}, 1, {windowEnd}, CASE WHEN 1 >= {threshold} THEN {lockEnd} END)
                ON CONFLICT (key) DO UPDATE SET
                    failures = CASE WHEN g.window_ends_at <= {now} THEN 1 ELSE g.failures + 1 END,
                    window_ends_at = CASE
                        WHEN g.window_ends_at <= {now} OR g.failures + 1 >= {threshold} THEN {windowEnd}
                        ELSE g.window_ends_at END,
                    locked_until = CASE
                        WHEN (CASE WHEN g.window_ends_at <= {now} THEN 1 ELSE g.failures + 1 END) >= {threshold} THEN {lockEnd}
                        ELSE g.locked_until END
                WHERE g.locked_until IS NULL OR g.locked_until <= {now}
                RETURNING g.failures, g.locked_until)
            SELECT true AS allowed, failures, locked_until FROM attempt
            UNION ALL
            SELECT false, g.failures, g.locked_until FROM sign_in_guards AS g
            WHERE g.key = {key} AND NOT EXISTS (SELECT 1 FROM attempt)
            """).ToListAsync(cancellationToken);

        // No row at all: the lock was written by a request whose commit this statement's snapshot does not see; refused.
        var outcome = rows.Count > 0 ? rows[0] : new Outcome(false, threshold, null);
        return new SignInGuardReservation(key, outcome.Allowed, outcome.Failures, outcome.LockedUntil, outcome.Allowed && outcome.Failures >= threshold);
    }

    /// <summary>
    /// Reserves an attempt by the network it comes from and then by the account, whose ceiling is higher (review SF-4). An
    /// attempt the account refuses does not count against the network.
    /// </summary>
    /// <param name="sourceKey">The key of the network.</param>
    /// <param name="limits">The limits of a network.</param>
    /// <param name="accountKey">The key of the account.</param>
    /// <param name="ceiling">The limits of the account over every network.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reservations.</returns>
    public async Task<SignInGuardPair> ReserveBothAsync(string sourceKey, SignInGuardLimits limits, string accountKey, SignInGuardLimits ceiling, CancellationToken cancellationToken)
    {
        var source = await ReserveAsync(sourceKey, limits, cancellationToken);
        if (!source.Allowed)
        {
            return new SignInGuardPair(source, null);
        }

        var account = await ReserveAsync(accountKey, ceiling, cancellationToken);
        if (!account.Allowed)
        {
            await ReleaseAsync(source, cancellationToken);
        }

        return new SignInGuardPair(source, account);
    }

    /// <summary>
    /// Takes back an attempt counted twice.
    /// </summary>
    /// <param name="pair">The reservations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ReleaseAsync(SignInGuardPair pair, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pair);
        await ReleaseAsync(pair.Source, cancellationToken);
        if (pair.Account is { } account)
        {
            await ReleaseAsync(account, cancellationToken);
        }
    }

    /// <summary>
    /// Takes a reservation back after the right password: it does not count, and the lock it started ends.
    /// </summary>
    /// <param name="reservation">The reservation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ReleaseAsync(SignInGuardReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (!reservation.Allowed)
        {
            return;
        }

        var key = reservation.Key;
        var locks = reservation.Locks;
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        FormattableString release = $"""
            UPDATE sign_in_guards
            SET failures = GREATEST(failures - 1, 0), locked_until = CASE WHEN {locks} THEN NULL ELSE locked_until END
            WHERE key = {key}
            """;
        await db.Database.ExecuteSqlAsync(release, cancellationToken);
    }

    /// <summary>
    /// Forgets the failures and the lock of a key (an administrator unlocks the account).
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ForgetAsync(string key, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<SignInGuard>().Where(g => g.Key == key).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Forgets the codes and the e-mails of an account's enrolment, of every network: an administrator reset the
    /// authenticator again or lifted the locks (review SF-4: the reset left the owner locked out of the new enrolment).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ForgetAuthenticatorCodesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var codes = AccountPart(AuthenticatorCodePurpose, userId);
        var mails = AccountPart(AuthenticatorCodeMailPurpose, userId);
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<SignInGuard>()
            .Where(g => g.Key.StartsWith(codes) || g.Key.StartsWith(mails))
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Gets until when a key is locked.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The end of the lock, or <see langword="null"/> when the key is not locked now.</returns>
    public async Task<DateTimeOffset?> LockedUntilAsync(string key, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<SignInGuard>().AsNoTracking()
            .Where(g => g.Key == key && g.LockedUntil > now)
            .Select(static g => g.LockedUntil)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes the rows whose window and lock are over (they would count nothing any more).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deleted rows.</returns>
    public async Task<int> CleanAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<SignInGuard>()
            .Where(g => g.WindowEndsAt <= now && (g.LockedUntil == null || g.LockedUntil <= now))
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// The first half of a key that names an account and a network: 128 bits of the purpose and the account, so every key of
    /// the account is found by it.
    /// </summary>
    /// <param name="purpose">What is counted.</param>
    /// <param name="userId">The account.</param>
    /// <returns>Half a key.</returns>
    private static string AccountPart(string purpose, Guid userId) => Hash(purpose + userId.ToString("D"))[..32];

    /// <summary>
    /// The second half of such a key: 128 bits of the network, or of the account as a whole.
    /// </summary>
    /// <param name="source">The network, or <see langword="null"/>.</param>
    /// <returns>Half a key.</returns>
    private static string SourcePart(string? source) => Hash(source is null ? "odc-account" : "odc-source:" + source)[..32];

    /// <summary>
    /// The hex SHA-256 of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The hash.</returns>
    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Cuts a moment to the microseconds PostgreSQL keeps, so a value read back equals the one written.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The moment in whole microseconds.</returns>
    private static DateTimeOffset Truncate(DateTimeOffset moment) => moment.AddTicks(-(moment.Ticks % 10));

    /// <summary>
    /// The row of a reservation.
    /// </summary>
    /// <param name="Allowed">Whether the attempt was counted (the key was not locked).</param>
    /// <param name="Failures">The failures counted now.</param>
    /// <param name="LockedUntil">The end of the lock, if any.</param>
    private sealed record Outcome(bool Allowed, int Failures, DateTimeOffset? LockedUntil);
}

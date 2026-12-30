using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Refresh token rotation with replay detection (RFC 9700 §2.2.2, §4.14.2): every refresh invalidates the presented token
/// and issues the next generation; an invalidated generation coming back revokes the whole family. Families also end on
/// sign-out, after the idle timeout or the absolute lifetime, and when the user's security stamp changes. The idle timeout
/// counts from what the person did (<see cref="RecordActivityAsync"/>), never from a refresh. Each operation uses its own
/// database context, so the context of the request stays untouched.
/// </summary>
/// <param name="scopeFactory">Creates scopes for the database context.</param>
/// <param name="dataProtection">Protects the family keys at rest.</param>
/// <param name="lifetime">The sign-in lifetime.</param>
/// <param name="jwt">The token options (reuse interval).</param>
/// <param name="organizations">How many servers renew sign-ins and share the limits.</param>
/// <param name="standings">The sign-ins that stood a moment ago (reads).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class RefreshTokenStore(
    IServiceScopeFactory scopeFactory,
    IDataProtectionProvider dataProtection,
    IOptions<SessionLifetimeOptions> lifetime,
    IOptions<JwtOptions> jwt,
    IOptions<OrganizationOptions> organizations,
    SignInStandings standings,
    TimeProvider timeProvider,
    ILogger<RefreshTokenStore> logger)
{
    /// <summary>
    /// Stands for the proof of a renewal that has none, or whose challenge is over: no generation is negative, so nothing is
    /// renewed and only a reuse is acted on.
    /// </summary>
    public const int NoProof = -1;

    /// <summary>
    /// How long a confirmation with a second factor lets the person do what needs one (audit AUTH-01).
    /// </summary>
    public static readonly TimeSpan ConfirmationLifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Protects the family keys.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector("ODC.Authentication.RefreshTokenFamily.v1");

    /// <summary>
    /// Bounds the renewals of one sign-in.
    /// </summary>
    private readonly RenewalLimiter _renewals = new(timeProvider, organizations.Value.Issuers());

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
    /// <param name="deviceSince">When the account first signed in on this device; now when nobody says.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sign-in and its first refresh token, or <see langword="null"/> when the account changed meanwhile.</returns>
    public async Task<RefreshResult?> CreateAsync(
        Guid userId,
        string securityStamp,
        string? authenticationMethod,
        bool isPersistent,
        string? ipAddress,
        string? userAgent,
        DateTimeOffset? deviceSince,
        CancellationToken cancellationToken)
    {
        var now = Truncate(timeProvider.GetUtcNow());
        var key = RefreshToken.NewKey();
        try
        {
            var family = new RefreshTokenFamily(userId, _protector.Protect(key), securityStamp, authenticationMethod, isPersistent, now, ExpiresAt(now, now), ipAddress, userAgent, deviceSince ?? now);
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
    /// rotation, gets the current token without another rotation (requests sent in parallel) — one from another network or
    /// browser is still served, since both change lawfully, but reported once per sign-in
    /// (<see cref="RefreshResult.FromElsewhere"/>); any other authentic but invalidated generation revokes the family. A
    /// refresh is no activity of the person and never moves the end of the sign-in. A sign-in that renews too often is put
    /// off (<see cref="RefreshStatus.Limited"/>, review PIPE-03), never before its token proved authentic; a reuse always
    /// revokes. A sign-in whose browser has renewed it with the key of its device is renewed by that key alone
    /// (<see cref="RefreshStatus.ProofRequired"/> otherwise): a proof is good for the one generation its challenge was issued
    /// for, and the rotation moves the generation on, so it works once. The first proof confirms the binding in the save of
    /// the rotation. A cookie of such a sign-in that comes alone from another network or browser is refused and reported once
    /// per sign-in too: it looks copied (review R1-D06). An invalidated token is a reuse with or without the key.
    /// </summary>
    /// <param name="token">The refresh token from the cookie.</param>
    /// <param name="provenGeneration">The generation a verified proof of the device's key answers for, <see cref="NoProof"/>
    /// at the address that asks for one, or <see langword="null"/> for a request that knows of no proof.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public Task<RefreshResult> RefreshAsync(string token, int? provenGeneration, string? ipAddress, string? userAgent, CancellationToken cancellationToken)
        => RefreshAfterAsync(token, provenGeneration, ipAddress, userAgent, beforeRotation: null, cancellationToken);

    /// <summary>
    /// Uses a refresh token (<see cref="RefreshAsync"/>) and lets the caller do, right before a rotation is saved, what must
    /// not fail after it — above all the signature of the new access token (review R1-D01: a key in hardware that answered
    /// later than the reuse interval left the browser with a token already rotated, and its next request ended the sign-in as
    /// a reuse).
    /// </summary>
    /// <param name="token">The refresh token from the cookie.</param>
    /// <param name="provenGeneration">The generation a verified proof of the device's key answers for, <see cref="NoProof"/>
    /// at the address that asks for one, or <see langword="null"/> for a request that knows of no proof.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <param name="beforeRotation">Called with the sign-in as it stands (no token) once the presented token proved to be the
    /// current one and may be rotated, before anything is changed; what it throws is thrown on and nothing is rotated. It is
    /// not called for a token that is answered without a rotation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<RefreshResult> RefreshAfterAsync(
        string token,
        int? provenGeneration,
        string? ipAddress,
        string? userAgent,
        Func<RefreshResult, CancellationToken, Task>? beforeRotation,
        CancellationToken cancellationToken)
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
                await DeleteAsync(db, family.Id);
                return new RefreshResult(RefreshStatus.Invalid, family.UserId);
            }

            if (generation == family.Generation)
            {
                if (LacksProof(family, provenGeneration))
                {
                    return ProofRequired(family) with { FromElsewhere = await LooksCopiedAsync(db, family, provenGeneration, ipAddress, userAgent, now) };
                }

                if (_renewals.FindPause(family.Id, rotates: true) is { } pause)
                {
                    return new RefreshResult(RefreshStatus.Limited, family.UserId, RetryAfter: pause);
                }

                if (beforeRotation is not null)
                {
                    await beforeRotation(Refreshed(family, token: null), cancellationToken);
                }

                // The rotation happens at the moment it is saved, not when the request came: the reuse interval of the token
                // before counts from it, however long the caller's work took (review R1-D01). Whether this request's own
                // token is a reuse is still judged below by the moment it came (now).
                var rotatedAt = timeProvider.GetUtcNow();
                family.Rotate(rotatedAt, ipAddress, userAgent);
                if (provenGeneration is not null)
                {
                    family.ConfirmBinding(rotatedAt);
                }

                try
                {
                    // The generation is a concurrency token: of two parallel refreshes only one rotates.
                    await db.SaveChangesAsync(cancellationToken);
                    _renewals.Count(family.Id, rotated: true);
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
                if (LacksProof(family, provenGeneration))
                {
                    return ProofRequired(family) with { FromElsewhere = await LooksCopiedAsync(db, family, provenGeneration, ipAddress, userAgent, now) };
                }

                if (_renewals.FindPause(family.Id, rotates: false) is { } pause)
                {
                    return new RefreshResult(RefreshStatus.Limited, family.UserId, RetryAfter: pause);
                }

                _renewals.Count(family.Id, rotated: false);
                var reported = family.IsElsewhere(ipAddress, userAgent) && await ReportAnomalyAsync(db, family, now);
                return Refreshed(family, RefreshToken.Format(key, family.Id, family.Generation)) with { FromElsewhere = reported };
            }

            if (generation < family.Generation)
            {
                // The token right before the current one, back in the browser it was rotated for: most likely the answer
                // with its successor was lost. The sign-in ends all the same — nobody can tell —, but it is no alarm.
                LogReuse(logger, family.Id, family.UserId, generation, family.Generation);
                await DeleteAsync(db, family.Id);
                return new RefreshResult(RefreshStatus.Reused, family.UserId, FromElsewhere: generation < family.Generation - 1 || family.IsElsewhere(ipAddress, userAgent));
            }

            return new RefreshResult(RefreshStatus.Invalid, family.UserId);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Tells how long a sign-in whose proofs of the device's key were refused too often
    /// (<see cref="RenewalLimiter.MaxRefusedProofs"/> a minute, each server its share) waits before another wrong one is
    /// audited and answered in full. Asked only for a proof that proved wrong: a right one never waits (review R1-D03).
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <returns>The pause, or <see langword="null"/> when a wrong proof is still counted and audited.</returns>
    public TimeSpan? FindProofPause(Guid signInId) => _renewals.FindProofPause(signInId);

    /// <summary>
    /// Counts a proof of the device's key that was refused for a sign-in.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    public void CountRefusedProof(Guid signInId) => _renewals.CountRefusedProof(signInId);

    /// <summary>
    /// Whether a proof the device did not make came from another network or browser than the last renewal and the owner was
    /// not told yet that the sign-in looks copied: the one report of a sign-in, the same as that of its cookie coming
    /// alone. Not cancelled with the request: whoever sent the proof must not keep the owner from hearing of it.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <returns><see langword="true"/> when the caller tells the owner.</returns>
    public async Task<bool> ClaimCopyReportAsync(Guid signInId, string? ipAddress, string? userAgent)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return await db.RefreshTokenFamilies.AsNoTracking().FirstOrDefaultAsync(f => f.Id == signInId, CancellationToken.None) is { } family
            && family.IsElsewhere(ipAddress, userAgent)
            && await ReportAnomalyAsync(db, family, timeProvider.GetUtcNow());
    }

    /// <summary>
    /// Finds the key the sign-in of a refresh token is bound to, so a proof can be checked before anything is rotated. Any
    /// generation finds it: what an invalidated one means is <see cref="RefreshAsync"/>'s to say.
    /// </summary>
    /// <param name="token">The refresh token from the cookie.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sign-in and its key, or <see langword="null"/> when the token is not authentic or its sign-in is over.</returns>
    public async Task<BoundDevice?> FindDeviceAsync(string token, CancellationToken cancellationToken)
    {
        if (!RefreshToken.TryParse(token, out var familyId, out _))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        var family = await db.RefreshTokenFamilies.AsNoTracking()
            .Where(f => f.Id == familyId && f.ExpiresAt > now)
            .Select(static f => new { f.UserId, f.ProtectedKey, f.BoundKey, f.BoundAlgorithm })
            .FirstOrDefaultAsync(cancellationToken);
        if (family is null || TryUnprotect(family.ProtectedKey) is not { } key)
        {
            return null;
        }

        var authentic = RefreshToken.Verify(token, key);
        CryptographicOperations.ZeroMemory(key);
        if (!authentic)
        {
            return null;
        }

        var device = family is { BoundKey: { } bound, BoundAlgorithm: { } algorithm } ? new DeviceKey(algorithm, bound) : null;
        return new BoundDevice(familyId, family.UserId, device);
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

        // The request changed the account (a name, the stamp): the next read must not see it as it was.
        standings.Changed();
        return rebound > 0 && await db.RefreshTokenFamilies.AsNoTracking().FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken) is { } family
            ? Refreshed(family, token: null)
            : null;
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
        => (await FindStandingAsync(familyId, userId, fresh: true, cancellationToken))?.SecurityStamp;

    /// <summary>
    /// Finds a sign-in that still stands (<see cref="FindCurrentStampAsync"/>) with the names of its person. A changing
    /// request asks the database; a read may be answered from what this server learned within
    /// <see cref="SignInStandings.Lifetime"/>.
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="fresh">Whether the database must be asked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sign-in, or <see langword="null"/> when it no longer stands.</returns>
    public async Task<SignInStanding?> FindStandingAsync(Guid familyId, Guid userId, bool fresh, CancellationToken cancellationToken)
    {
        if (!fresh && standings.Find(familyId, userId) is { } known)
        {
            return known;
        }

        var generation = standings.Generation;
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        var found = await db.RefreshTokenFamilies.AsNoTracking()
            .Where(f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now)
            .Join(
                db.Users.Where(static u => u.IsActive),
                static f => new { Id = f.UserId, Stamp = (string?)f.SecurityStamp },
                static u => new { u.Id, Stamp = u.SecurityStamp },
                static (f, u) => new { f.SecurityStamp, f.ExpiresAt, u.LastName, u.FirstName, u.MiddleName, u.Email })
            .FirstOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        var standing = new SignInStanding(
            userId,
            found.SecurityStamp,
            found.ExpiresAt,
            PersonName.Full(found.LastName, found.FirstName, found.MiddleName),
            PersonName.Short(found.LastName, found.FirstName, found.MiddleName),
            found.Email ?? string.Empty);
        standings.Keep(familyId, standing, generation);
        return standing;
    }

    /// <summary>
    /// Tells how long a sign-in still lasts, without prolonging it.
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left, or <see langword="null"/> when the sign-in is over.</returns>
    public async Task<SignInLifetime?> GetLifetimeAsync(Guid familyId, Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await ReadLifetimeAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), familyId, userId, cancellationToken);
    }

    /// <summary>
    /// Records that the person was active and moves the end of the sign-in to the idle timeout after it, never past the
    /// absolute lifetime. A sign-in that is over by now is not brought back, and an older report than the last one (another
    /// tab) moves nothing.
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="ago">How long ago the person was active.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left, or <see langword="null"/> when the sign-in is over.</returns>
    public async Task<SignInLifetime?> RecordActivityAsync(Guid familyId, Guid userId, TimeSpan ago, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        var active = ago > TimeSpan.Zero ? now - ago : now;
        var createdAt = await db.RefreshTokenFamilies.Where(f => f.Id == familyId && f.UserId == userId).Select(static f => (DateTimeOffset?)f.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (createdAt is not { } created)
        {
            return null;
        }

        var expiresAt = ExpiresAt(created, active);
        await db.RefreshTokenFamilies
            .Where(f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now && f.LastActivityAt < active)
            .ExecuteUpdateAsync(s => s.SetProperty(static f => f.LastActivityAt, active).SetProperty(static f => f.ExpiresAt, expiresAt), cancellationToken);
        return await ReadLifetimeAsync(db, familyId, userId, cancellationToken);
    }

    /// <summary>
    /// Records that the person proved with a second factor that it is them (audit AUTH-01): what needs a fresh confirmation
    /// is open to this sign-in — no other one of theirs — for <see cref="ConfirmationLifetime"/>. The caller checked the
    /// factor. A sign-in that is over confirms nothing.
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the sign-in stands and is confirmed now.</returns>
    public async Task<bool> ConfirmAsync(Guid familyId, Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        return await db.RefreshTokenFamilies
            .Where(f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(static f => f.ConfirmedAt, now), cancellationToken) > 0;
    }

    /// <summary>
    /// Whether a sign-in was confirmed with a second factor within <see cref="ConfirmationLifetime"/>, as the database
    /// holds it now.
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<bool> IsConfirmedAsync(Guid familyId, Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        var since = now - ConfirmationLifetime;
        return await db.RefreshTokenFamilies.AnyAsync(f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now && f.ConfirmedAt > since, cancellationToken);
    }

    /// <summary>
    /// Ends a sign-in (sign-out, or a new sign-in replacing it in the same browser). It takes no cancellation token: a
    /// closed tab must not leave the sign-in alive.
    /// </summary>
    /// <param name="familyId">The family.</param>
    /// <returns>A task that completes when the family is gone.</returns>
    public async Task RevokeAsync(Guid familyId)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await DeleteAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), familyId);
    }

    /// <summary>
    /// Ends the sign-in of a refresh token, when the token is authentic (sign-out without a valid access token); like
    /// <see cref="RevokeAsync(Guid)"/> it runs to its end.
    /// </summary>
    /// <param name="token">The refresh token.</param>
    /// <returns>A task that completes when the family is gone.</returns>
    public async Task RevokeAsync(string token)
    {
        if (!RefreshToken.TryParse(token, out var familyId, out _))
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var protectedKey = await db.RefreshTokenFamilies.Where(f => f.Id == familyId).Select(static f => f.ProtectedKey).FirstOrDefaultAsync(CancellationToken.None);
        if (protectedKey is not null && TryUnprotect(protectedKey) is { } key)
        {
            var authentic = RefreshToken.Verify(token, key);
            CryptographicOperations.ZeroMemory(key);
            if (authentic)
            {
                await DeleteAsync(db, familyId);
            }
        }
    }

    /// <summary>
    /// Finds which of several sign-ins still stand, by the rule of <see cref="FindCurrentStampAsync"/> and in one query (the
    /// regular check of the live connections, review PIPE-04).
    /// </summary>
    /// <param name="familyIds">The families.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those that stand.</returns>
    public async Task<IReadOnlySet<Guid>> FindStandingIdsAsync(IReadOnlyCollection<Guid> familyIds, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = timeProvider.GetUtcNow();
        return await db.RefreshTokenFamilies
            .Where(f => familyIds.Contains(f.Id) && f.ExpiresAt > now && db.Users.Any(u => u.Id == f.UserId && u.IsActive && u.SecurityStamp == f.SecurityStamp))
            .Select(static f => f.Id)
            .ToHashSetAsync(cancellationToken);
    }

    /// <summary>
    /// Truncates a moment to whole seconds, the resolution of JWT times.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The truncated moment.</returns>
    private static DateTimeOffset Truncate(DateTimeOffset moment) => DateTimeOffset.FromUnixTimeSeconds(moment.ToUnixTimeSeconds());

    /// <summary>
    /// Whether a renewal lacks the proof it needs: at the address that takes one, a proof of the current generation; anywhere
    /// else, nothing until the binding is confirmed, and everything after it.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <param name="provenGeneration">The generation proved.</param>
    /// <returns>The result.</returns>
    private static bool LacksProof(RefreshTokenFamily family, int? provenGeneration)
        => provenGeneration is { } proven ? proven != family.Generation : family.NeedsDeviceProof;

    /// <summary>
    /// Describes what a sign-in is.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <returns>The sign-in.</returns>
    private static SignInContext SignInOf(RefreshTokenFamily family)
        => new(family.Id, family.CreatedAt, family.AuthenticationMethod, family.IsPersistent);

    /// <summary>
    /// Builds the result of a renewal that needs a proof.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <returns>The result.</returns>
    private static RefreshResult ProofRequired(RefreshTokenFamily family)
        => new(RefreshStatus.ProofRequired, family.UserId, SignInOf(family), Generation: family.Generation, NeedsDeviceProof: family.NeedsDeviceProof);

    /// <summary>
    /// Whether the cookie of a sign-in that renews only with its device looks copied and nobody was told yet (review R1-D06):
    /// it came without a word of the key, from another network or browser than the last renewal. The browser that keeps the
    /// key renews by itself before it sends anything else. A request to the address that takes proofs is none: the browser
    /// asks there for its challenge, on a new network too, and a wrong proof is reported by <see cref="ClaimCopyReportAsync"/>.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="family">The family.</param>
    /// <param name="provenGeneration">The generation proved, or <see langword="null"/> for a request that knows of no proof.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>Whether this request reports it.</returns>
    private static async Task<bool> LooksCopiedAsync(MasterDbContext db, RefreshTokenFamily family, int? provenGeneration, string? ipAddress, string? userAgent, DateTimeOffset now)
        => provenGeneration is null && family.IsElsewhere(ipAddress, userAgent) && await ReportAnomalyAsync(db, family, now);

    /// <summary>
    /// Claims the only report of a sign-in whose token came from elsewhere: of parallel requests one gets it.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="family">The family.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>Whether this request reports it.</returns>
    private static async Task<bool> ReportAnomalyAsync(MasterDbContext db, RefreshTokenFamily family, DateTimeOffset now)
        => family.AnomalyReportedAt is null
            && await db.RefreshTokenFamilies
                .Where(f => f.Id == family.Id && f.AnomalyReportedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(static f => f.AnomalyReportedAt, now), CancellationToken.None) > 0;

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
    /// Builds a successful result.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <param name="token">The refresh token to keep, or <see langword="null"/> to keep the current cookie.</param>
    /// <returns>The result.</returns>
    private RefreshResult Refreshed(RefreshTokenFamily family, string? token)
        => new(
            RefreshStatus.Refreshed,
            family.UserId,
            SignInOf(family),
            family.SecurityStamp,
            token,
            family.ExpiresAt,
            family.CreatedAt + lifetime.Value.AbsoluteLifetime,
            Generation: family.Generation,
            NeedsDeviceProof: family.NeedsDeviceProof);

    /// <summary>
    /// Deletes a family whatever its generation is by now (JWT-02: a deletion that asked for the generation it had read
    /// deleted nothing when a parallel request rotated the token in between, and the ended sign-in went on), and whatever
    /// becomes of the request. A rotation under way finds no row then and answers <see cref="RefreshStatus.Invalid"/>.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="familyId">The family.</param>
    /// <returns>A task that completes when the family is deleted.</returns>
    private async Task DeleteAsync(MasterDbContext db, Guid familyId)
    {
        await db.RefreshTokenFamilies.Where(f => f.Id == familyId).ExecuteDeleteAsync(CancellationToken.None);
        standings.Ended(familyId);
    }

    /// <summary>
    /// Reads how long a sign-in still lasts.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="familyId">The family.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left, or <see langword="null"/> when the sign-in is over.</returns>
    private async Task<SignInLifetime?> ReadLifetimeAsync(MasterDbContext db, Guid familyId, Guid userId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var family = await db.RefreshTokenFamilies.AsNoTracking()
            .Where(f => f.Id == familyId && f.UserId == userId && f.ExpiresAt > now)
            .Select(static f => new { f.CreatedAt, f.ExpiresAt })
            .FirstOrDefaultAsync(cancellationToken);
        return family is null ? null : new SignInLifetime(family.ExpiresAt - now, family.ExpiresAt < family.CreatedAt + lifetime.Value.AbsoluteLifetime);
    }

    /// <summary>
    /// Computes the end of a sign-in: the idle timeout from the last activity, but never past the absolute lifetime.
    /// </summary>
    /// <param name="createdAt">The sign-in moment.</param>
    /// <param name="activeAt">The moment of the last activity.</param>
    /// <returns>The expiration.</returns>
    private DateTimeOffset ExpiresAt(DateTimeOffset createdAt, DateTimeOffset activeAt)
    {
        var idle = activeAt + lifetime.Value.IdleTimeout;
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

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// Saves a change of an account that other requests change at the same time (review R1-V04). Identity saves an account
/// with its concurrency stamp, and every attempt of a second factor or a current password changes the stamp in the
/// database (<see cref="AccountLockout"/>: one atomic <c>UPDATE</c> per attempt), so a request whose account was loaded
/// before a parallel attempt fails its save on the stamp — and a request that ignored that failure kept the stale account
/// in its change tracker, so the next save of the request (the audit entry of a completed sign-in) failed too and the
/// owner with a right code got 409, while the replay marker of the authenticator lost that way counted a right code as
/// wrong. <see cref="SaveAsync"/> runs the change, and when its save loses such a race, reads the account (and its tokens,
/// logins and claims the request tracks) again and runs the change again, at most <see cref="MaxAttempts"/> times.
/// </summary>
/// <remarks>
/// The change is run again on the account as the database holds it, so it must decide again everything it decided on
/// the account it read before: the replay marker of the authenticator checks the last step used again (a step another
/// request used meanwhile stays refused), a recovery code is looked for again among the codes left. A change that only
/// sets values (a security stamp, the moment of a sign-in) is simply made again. Unsaved changes of the account made
/// before the call are lost with the reload: call it with the account saved, and make the whole change inside it.
/// <para>
/// It also knows the sign-in the request was authenticated with (<see cref="Authenticated"/>, told by the token handler),
/// because a change of one's own account must not outlive it (review R1-A02): a request authenticated before an
/// administrator's "end all sessions" read the account again after it and still saved its new address or password.
/// <see cref="SaveOwnAsync"/> asks in the transaction of the save whether that sign-in still stands — its family exists and
/// is bound to the security stamp the account has now — and throws <see cref="SignInEndedException"/> otherwise;
/// <see cref="EnsureSignInStandsAsync"/> asks for a change saved in another way.
/// The completion of a sign-in asks none of this: it ends the family the browser had before.
/// </para>
/// </remarks>
/// <param name="db">The master database context of the request (Identity's store uses the same one).</param>
/// <param name="standings">The sign-ins this server takes for standing: forgotten when a security stamp changes.</param>
/// <param name="logger">The logger.</param>
public sealed partial class AccountSaves(MasterDbContext db, SignInStandings standings, ILogger<AccountSaves> logger)
{
    /// <summary>
    /// The most times a change is run before its conflict is reported.
    /// </summary>
    public const int MaxAttempts = 5;

    /// <summary>
    /// The primary key of the account's tokens: two requests adding the same token (the first replay marker of an
    /// authenticator) race on it.
    /// </summary>
    private const string TokenKey = "pk_user_tokens";

    /// <summary>
    /// The security stamps the changes of this request replaced, in order (<see cref="OwnsStamp"/>).
    /// </summary>
    private readonly List<(Guid UserId, string? From, string? To)> _stamps = [];

    /// <summary>
    /// The account's security stamp the change under way started from: the one it had when the attempt began, or when the
    /// attempt read the account again (<see cref="RefreshAsync"/>).
    /// </summary>
    private string? _startedFrom;

    /// <summary>
    /// The person and the refresh token family the request was authenticated with; none for a request without a sign-in and
    /// for the server's own work.
    /// </summary>
    private (Guid UserId, Guid FamilyId)? _signIn;

    /// <summary>
    /// Gets the result of a change whose save lost a race (the code Identity gives a concurrency failure).
    /// </summary>
    public static IdentityResult Conflict { get; } = IdentityResult.Failed(new IdentityError
    {
        Code = nameof(IdentityErrorDescriber.ConcurrencyFailure),
        Description = nameof(IdentityErrorDescriber.ConcurrencyFailure),
    });

    /// <summary>
    /// Gets the result of a change that refused itself on the account as it is now (no race: it is not made again).
    /// </summary>
    public static IdentityResult Refused { get; } = IdentityResult.Failed(new IdentityError { Code = "refused", Description = "refused" });

    /// <summary>
    /// Whether a result is a save that lost a race to another change of the account.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns><see langword="true"/> for a concurrency failure.</returns>
    public static bool IsConflict(IdentityResult result)
        => result is { Succeeded: false } && result.Errors.Any(static e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure));

    /// <summary>
    /// Tells which sign-in the request was authenticated with, checked against the database (a changing request, a renewed
    /// sign-in): the changes of that person's own account hold only while it stands (review R1-A02).
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="familyId">The refresh token family of the sign-in.</param>
    public void Authenticated(Guid userId, Guid familyId) => _signIn = (userId, familyId);

    /// <summary>
    /// Runs a change that ends in a save of the account; when the save loses a race to another change of the account, reads
    /// the account again and runs the change again. Whatever the outcome, the request's change tracker holds no stale state
    /// of the account afterwards, so its later saves go through.
    /// </summary>
    /// <param name="user">The account (tracked by the request's context, or attached by the change).</param>
    /// <param name="change">Makes the change on the account as it is now and saves it (Identity's methods do both).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change's result: its success, its own failure, or <see cref="Conflict"/> after
    /// <see cref="MaxAttempts"/> lost races.</returns>
    public async Task<IdentityResult> SaveAsync(User user, Func<Task<IdentityResult>> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(change);
        for (var attempt = 1; ; attempt++)
        {
            IdentityResult result;
            _startedFrom = user.SecurityStamp;
            try
            {
                result = await change();
            }
            catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || DatabaseErrors.IsUniqueViolation(exception, TokenKey))
            {
                result = Conflict;
            }

            if (!IsConflict(result))
            {
                if (result.Succeeded && user.SecurityStamp != _startedFrom)
                {
                    _stamps.Add((user.Id, _startedFrom, user.SecurityStamp));
                    standings.StampChanged(user.Id, _signIn is { } own && own.UserId == user.Id ? own.FamilyId : null);
                }

                return result;
            }

            // What the lost save left in the change tracker goes: the account, its tokens, logins and claims as the
            // database holds them now.
            await RefreshAsync(user, cancellationToken);
            if (attempt >= MaxAttempts)
            {
                LogGaveUp(logger, user.Id, attempt);
                return result;
            }
        }
    }

    /// <summary>
    /// Whether the account's security stamp became another one by the changes of this very request alone (review R1-Z01):
    /// the owner changed the password or signed out elsewhere in this browser. The stamp each change replaced is the one
    /// the account had when the successful attempt ran, so a stamp an administrator set in between (the attempt made again
    /// on the account read again) breaks the chain: the sign-in of the request was ended, and the request's own change
    /// after that does not bring it back.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="from">The stamp the request was authenticated under.</param>
    /// <param name="to">The stamp of the account now.</param>
    /// <returns><see langword="true"/> when they are the same or only this request's changes lie between them.</returns>
    public bool OwnsStamp(Guid userId, string from, string to)
    {
        var current = from;
        foreach (var (user, replaced, set) in _stamps)
        {
            if (user == userId && replaced == current && set is not null)
            {
                current = set;
            }
        }

        return current == to;
    }

    /// <summary>
    /// Runs a change like <see cref="SaveAsync"/>, each attempt in a transaction of its own: committed when the change
    /// succeeded, rolled back when it refused or its save lost a race, with whatever statements it executed (review
    /// R1-X02). The execution strategy may run an attempt again after a lost connection, so the change is told whether it
    /// is the first run: a later one reads the account again before it decides.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="change">Makes and saves the change; given whether it runs for the first time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change's result, as <see cref="SaveAsync"/> returns it.</returns>
    public Task<IdentityResult> SaveInTransactionAsync(User user, Func<bool, Task<IdentityResult>> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var runs = 0;
        return SaveAsync(
            user,
            () => db.Database.CreateExecutionStrategy().ExecuteAsync(
                async ct =>
                {
                    await using var transaction = await db.Database.BeginTransactionAsync(ct);
                    var result = await change(++runs == 1);
                    if (result.Succeeded)
                    {
                        await transaction.CommitAsync(ct);
                    }

                    return result;
                },
                cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Runs a change of an account like <see cref="SaveAsync"/>; when it is the account of the person the request is
    /// authenticated as, only while their sign-in stands (review R1-A02), asked in the transaction of the save: the
    /// family's row is locked until the commit, so a sign-out waits for the change or comes before it, and an
    /// administrator's change of the account after the question fails the save on the concurrency stamp — the next
    /// attempt asks again and finds the sign-in ended.
    /// </summary>
    /// <remarks>
    /// A change of the stamp the browser goes on after (<paramref name="continues"/>: a new password, "sign out on other
    /// devices") binds the family to the new stamp in the same transaction (review R1-A03: bound only after the commit, two
    /// such changes of one browser at once signed it out — the first one's stamp was gone when it bound the family, and the
    /// second had not been authenticated under it). The second one waits for the family, finds it bound to the account's
    /// stamp and goes on from there; a stamp an administrator set is bound to no family, so it still ends every sign-in
    /// (review R1-Z01).
    /// </remarks>
    /// <param name="user">The account.</param>
    /// <param name="change">Makes the change on the account as it is now and saves it.</param>
    /// <param name="continues">Whether the sign-in of the request goes on under the security stamp the change sets.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change's result, as <see cref="SaveAsync"/> returns it.</returns>
    /// <exception cref="SignInEndedException">The sign-in of the request was ended; nothing was saved.</exception>
    public Task<IdentityResult> SaveOwnAsync(User user, Func<Task<IdentityResult>> change, bool continues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(change);
        if (_signIn is not { } signIn || signIn.UserId != user.Id)
        {
            return SaveAsync(user, change, cancellationToken);
        }

        var saved = false;
        return SaveInTransactionAsync(
            user,
            async first =>
            {
                if (saved)
                {
                    // The connection was lost between the save and the commit, and the execution strategy runs the attempt
                    // again: what the request added to the save (the audit entry, the notice) counts as written and would
                    // be missing from a second one, so the change fails as a whole.
                    throw new InvalidOperationException($"The commit of a change of account {user.Id} was lost.");
                }

                if (!first)
                {
                    await RefreshAsync(user, cancellationToken);
                }

                await EnsureSignInStandsAsync(user.Id, SignInLock.Family, cancellationToken);
                var result = await change();
                saved = result.Succeeded;
                if (continues && result.Succeeded && user.SecurityStamp is { } stamp)
                {
                    await db.RefreshTokenFamilies
                        .Where(f => f.Id == signIn.FamilyId && f.UserId == signIn.UserId)
                        .ExecuteUpdateAsync(s => s.SetProperty(static f => f.SecurityStamp, stamp), cancellationToken);
                }

                return result;
            },
            cancellationToken);
    }

    /// <summary>
    /// Refuses a change of the request person's own account when their sign-in was ended since the request was
    /// authenticated (review R1-A02), as the database holds it at this moment: its family must exist and be bound to the
    /// account's security stamp (or only this request's own changes lie between them, <see cref="OwnsStamp"/>), and the
    /// account must be active. The account the change is made on must have been read before the question. The family is
    /// locked before the account is read, so a parallel change of the same browser is seen whole, with the family it
    /// bound. Another person's account is not asked about.
    /// </summary>
    /// <remarks>
    /// The end of the family by time (<see cref="RefreshTokenFamily.ExpiresAt"/>) is deliberately not asked about (review
    /// R1-B02), unlike in <see cref="RefreshTokenStore.FindStandingAsync"/>, which lets a request in: a sign-in that ran
    /// out was ended by nobody, so a request let in while it stood finishes its change, and its answer continues nothing.
    /// </remarks>
    /// <param name="userId">The account being changed.</param>
    /// <param name="locks">What stays locked until the end of the transaction.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="SignInEndedException">The sign-in was ended.</exception>
    public async Task EnsureSignInStandsAsync(Guid userId, SignInLock locks, CancellationToken cancellationToken)
    {
        if (_signIn is not { } signIn || signIn.UserId != userId)
        {
            return;
        }

        if (locks != SignInLock.None)
        {
            await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\" FROM refresh_token_families WHERE id = {signIn.FamilyId} FOR UPDATE").ToListAsync(cancellationToken);
        }

        if (locks == SignInLock.FamilyAndAccount)
        {
            await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\" FROM users WHERE id = {userId} FOR NO KEY UPDATE").ToListAsync(cancellationToken);
        }

        var state = await db.RefreshTokenFamilies.AsNoTracking()
            .Where(f => f.Id == signIn.FamilyId && f.UserId == userId)
            .Join(db.Users, static f => f.UserId, static u => u.Id, static (f, u) => new { Bound = f.SecurityStamp, Current = u.SecurityStamp, u.IsActive })
            .FirstOrDefaultAsync(cancellationToken);
        if (state is not { IsActive: true, Current: { } current } || !OwnsStamp(userId, state.Bound, current))
        {
            LogEnded(logger, userId);
            throw new SignInEndedException();
        }
    }

    /// <summary>
    /// Reads the account and the rows of it the request tracks (tokens, logins, claims, passkeys) again, as the database holds them
    /// now: what the request changed and did not save is forgotten. Called after a lost race, and when an attempt of a
    /// second factor found the account changed since the request read it (<see cref="LockoutReservation.Current"/>, review
    /// R1-Y01), so the request decides on the account as it is.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RefreshAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var id = user.Id;
        var related = db.ChangeTracker.Entries<IdentityUserToken<Guid>>().Where(e => e.Entity.UserId == id).Cast<EntityEntry>()
            .Concat(db.ChangeTracker.Entries<IdentityUserLogin<Guid>>().Where(e => e.Entity.UserId == id))
            .Concat(db.ChangeTracker.Entries<IdentityUserClaim<Guid>>().Where(e => e.Entity.UserId == id))
            .Concat(db.ChangeTracker.Entries<Passkey>().Where(e => e.Entity.UserId == id))
            .ToList();
        foreach (var entry in related)
        {
            await ReloadAsync(entry, cancellationToken);
        }

        await db.Entry(user).ReloadAsync(cancellationToken);

        // Read again inside an attempt (the execution strategy runs it again): the change starts from this stamp, never
        // from the one the attempt began with — a stamp an administrator set in between is not the request's own.
        _startedFrom = user.SecurityStamp;
    }

    /// <summary>
    /// Reads an entry again; one added by the lost save is forgotten.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task ReloadAsync(EntityEntry entry, CancellationToken cancellationToken)
    {
        if (entry.State == EntityState.Added)
        {
            entry.State = EntityState.Detached;
            return;
        }

        await entry.ReloadAsync(cancellationToken);
    }

    /// <summary>
    /// Logs a change refused because the sign-in of its request was ended.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The sign-in of account {UserId} was ended since the request was authenticated: its change of the account was refused")]
    private static partial void LogEnded(ILogger logger, Guid userId);

    /// <summary>
    /// Logs a change that lost every race.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    /// <param name="attempts">The attempts made.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A change of account {UserId} lost {Attempts} races to other changes of the account and was not saved")]
    private static partial void LogGaveUp(ILogger logger, Guid userId, int attempts);
}

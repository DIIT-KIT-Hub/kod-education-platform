using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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
/// </remarks>
/// <param name="db">The master database context of the request (Identity's store uses the same one).</param>
/// <param name="logger">The logger.</param>
public sealed partial class AccountSaves(MasterDbContext db, ILogger<AccountSaves> logger)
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
            var stamp = user.SecurityStamp;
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
                if (result.Succeeded && user.SecurityStamp != stamp)
                {
                    _stamps.Add((user.Id, stamp, user.SecurityStamp));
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
    /// Reads the account and the rows of it the request tracks (tokens, logins, claims) again, as the database holds them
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
            .ToList();
        foreach (var entry in related)
        {
            await ReloadAsync(entry, cancellationToken);
        }

        await db.Entry(user).ReloadAsync(cancellationToken);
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
    /// Logs a change that lost every race.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    /// <param name="attempts">The attempts made.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A change of account {UserId} lost {Attempts} races to other changes of the account and was not saved")]
    private static partial void LogGaveUp(ILogger logger, Guid userId, int attempts);
}

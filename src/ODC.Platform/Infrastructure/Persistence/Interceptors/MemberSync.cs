using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Keeps the organizations' copies of the accounts (<see cref="Member"/>) up to date: after the master database saved new
/// or changed accounts, their profiles go to the databases of the organizations they work in (<see cref="Tenancy.Members.MemberCopies"/>),
/// each in a scope of its own (so the request's own pending changes there are not saved early). Inside a transaction the
/// copies wait for the commit and are dropped on a rollback. Catches every way an account changes, the Identity managers
/// included. Only real profile changes are copied at once; a change of nothing but the last sign-in (every sign-in) is
/// left to the queue, so signing in never waits for the organizations' databases.
/// </summary>
/// <remarks>
/// Every such change also writes a row of the queue (<see cref="MemberRepairs"/>) in its own transaction, right before the
/// commit (<see cref="QueueAsync"/>, called by <see cref="MemberQueueInterceptor"/>), and the copies remove it once they
/// are written: a crash, a cancelled request or a database that is down in between leaves the row, and
/// <see cref="MemberRepairService"/> writes the copies.
/// </remarks>
/// <param name="copy">Writes profiles to the organizations' databases now, and settles their rows of the queue.</param>
/// <param name="repairs">The queue, or <see langword="null"/> without one (the tests' master beside one organization's
/// database): the last sign-ins are not copied then.</param>
internal sealed class MemberSync(
    Func<IReadOnlyCollection<MemberProfile>, IReadOnlyCollection<MemberRepairTicket>, CancellationToken, Task> copy,
    MemberRepairs? repairs) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    /// <summary>
    /// How often the copies of the same people are written before a save that keeps losing to another writer fails.
    /// </summary>
    private const int MaxCopyAttempts = 3;

    /// <summary>
    /// The profiles of accounts before the Identity store attached them (it marks every property changed, so the
    /// original values no longer tell what changed); <see langword="null"/> for an account it got detached.
    /// </summary>
    private static readonly ConditionalWeakTable<User, Snapshot> Before = [];

    /// <summary>
    /// The profiles of the accounts the current save adds or changes, and whether they are copied at once.
    /// </summary>
    private List<(MemberProfile Profile, bool Now)> _saving = [];

    /// <summary>
    /// The profiles saved inside a transaction that is not committed yet.
    /// </summary>
    private List<(MemberProfile Profile, bool Now)> _waiting = [];

    /// <summary>
    /// The rows of the queue the committing transaction wrote for its accounts.
    /// </summary>
    private IReadOnlyList<MemberRepairTicket> _tickets = [];

    /// <summary>
    /// Whether the save under way changed the context's transaction behavior.
    /// </summary>
    private bool _restore;

    /// <summary>
    /// Gets a value indicating whether the transaction that commits is a save's own: the save is reported right after its
    /// commit and writes the copies then, with the rows of the queue that commit wrote. Copying at the commit already
    /// would find no profile yet and forget those rows, which then stayed in the queue for the round to copy again.
    /// </summary>
    private bool SaveCommits => _saving.Count > 0;

    /// <summary>
    /// Copies the given profiles into the organization's database.
    /// </summary>
    /// <param name="organization">The organization's database.</param>
    /// <param name="profiles">The profiles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task CopyAsync(OrganizationDbContext organization, IReadOnlyCollection<MemberProfile> profiles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(profiles);
        if (profiles.Count == 0)
        {
            return;
        }

        // The latest profile of each account wins.
        var latest = profiles.GroupBy(static p => p.Id).Select(static g => g.Last()).ToList();
        var ids = latest.Select(static p => p.Id).ToList();
        for (var attempt = 1; ; attempt++)
        {
            var members = await organization.Members.Where(m => ids.Contains(m.Id)).ToDictionaryAsync(static m => m.Id, cancellationToken);
            foreach (var profile in latest)
            {
                if (members.TryGetValue(profile.Id, out var member))
                {
                    member.Copy(profile);
                }
                else
                {
                    organization.Members.Add(new Member(profile));
                }
            }

            try
            {
                await organization.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException exception) when (attempt < MaxCopyAttempts && DatabaseErrors.IsUniqueViolation(exception))
            {
                // Another request copied one of these people first (the parallel requests of a page a platform
                // administrator opens in an organization for the first time): the copies are read again and the
                // profiles written over them, instead of the request answering 409.
                foreach (var entry in organization.ChangeTracker.Entries<Member>().Where(e => ids.Contains(e.Entity.Id)).ToList())
                {
                    entry.State = EntityState.Detached;
                }
            }
        }
    }

    /// <summary>
    /// Remembers an account's profile before the Identity store attaches and marks it (called by the store).
    /// </summary>
    /// <param name="context">The master database.</param>
    /// <param name="user">The account.</param>
    public static void RememberBefore(DbContext context, User user)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(user);
        if (Before.TryGetValue(user, out _))
        {
            return;
        }

        var entry = context.Entry(user);
        Before.Add(user, new Snapshot(entry.State is EntityState.Unchanged or EntityState.Modified ? MemberProfile.Of((User)entry.OriginalValues.ToObject()) : null));
    }

    /// <summary>
    /// Writes the rows of the queue for the accounts a transaction changed, inside it and right before its commit.
    /// </summary>
    /// <param name="transaction">The committing transaction.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task QueueAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        // A save of its own commits before it is reported as saved, a transaction somebody opened after its saves were. A
        // commit made again after a broken connection writes the rows again.
        _tickets = [];
        List<(Guid UserId, bool CopiedNow)> accounts = [.. _waiting.Concat(_saving).GroupBy(static c => c.Profile.Id).Select(static g => (g.Key, g.Any(static c => c.Now)))];
        if (repairs is null || accounts.Count == 0)
        {
            return;
        }

        if (transaction is not NpgsqlTransaction { Connection: { } connection } npgsql)
        {
            throw new InvalidOperationException("The queue of the member copies needs a PostgreSQL transaction.");
        }

        _tickets = await repairs.QueueAsync(connection, npgsql, accounts, cancellationToken);
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (Saved(eventData.Context))
        {
            FlushAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (Saved(eventData.Context))
        {
            await FlushAsync(cancellationToken);
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Abandon(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Abandon(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Abandon(eventData.Context);
        base.SaveChangesCanceled(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Abandon(eventData.Context);
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    /// <inheritdoc />
    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        if (!SaveCommits)
        {
            FlushAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    /// <inheritdoc />
    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        => SaveCommits ? Task.CompletedTask : FlushAsync(cancellationToken);

    /// <inheritdoc />
    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => _waiting = [];

    /// <inheritdoc />
    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        _waiting = [];
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) => _waiting = [];

    /// <inheritdoc />
    public Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _waiting = [];
        return Task.CompletedTask;
    }

    /// <summary>
    /// Whether a changed account is copied at once (its profile changed) or later (only the last sign-in changed), or
    /// not at all (nothing the copies hold changed).
    /// </summary>
    /// <param name="entry">The account's entry.</param>
    /// <returns><see langword="true"/> now, <see langword="false"/> later, <see langword="null"/> not at all.</returns>
    private static bool? CopyNow(EntityEntry<User> entry)
    {
        if (entry.State == EntityState.Added)
        {
            return true;
        }

        var before = Before.TryGetValue(entry.Entity, out var remembered) ? remembered.Profile : MemberProfile.Of((User)entry.OriginalValues.ToObject());
        var now = MemberProfile.Of(entry.Entity);
        if (before is null || before with { LastSignInAt = null } != now with { LastSignInAt = null })
        {
            return true;
        }

        return before.LastSignInAt != now.LastSignInAt ? false : null;
    }

    /// <summary>
    /// Forgets the remembered profiles of a context's accounts once they were saved.
    /// </summary>
    /// <param name="context">The context.</param>
    private static void Forget(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<User>())
        {
            Before.Remove(entry.Entity);
        }
    }

    /// <summary>
    /// Takes the profiles of the accounts the save adds or changes.
    /// </summary>
    /// <param name="context">The saving context.</param>
    private void Collect(DbContext? context)
    {
        if (context is null)
        {
            _saving = [];
            return;
        }

        _saving =
        [
            .. context.ChangeTracker.Entries<User>()
                .Where(static e => e.State is EntityState.Added or EntityState.Modified)
                .Select(static e => (Entry: e, Now: CopyNow(e)))
                .Where(static c => c.Now is not null)
                .Select(static c => (MemberProfile.Of(c.Entry.Entity), c.Now!.Value)),
        ];

        // A single statement would commit without a transaction, and so without its row of the queue.
        if (repairs is not null && _saving.Count > 0 && context.Database.AutoTransactionBehavior == AutoTransactionBehavior.WhenNeeded)
        {
            context.Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;
            _restore = true;
        }
    }

    /// <summary>
    /// Forgets the accounts of a save that did not happen.
    /// </summary>
    /// <param name="context">The context.</param>
    private void Abandon(DbContext? context)
    {
        _saving = [];
        Restore(context);
    }

    /// <summary>
    /// Gives the context its own transaction behavior back after the save.
    /// </summary>
    /// <param name="context">The context.</param>
    private void Restore(DbContext? context)
    {
        if (_restore && context is not null)
        {
            context.Database.AutoTransactionBehavior = AutoTransactionBehavior.WhenNeeded;
            _restore = false;
        }
    }

    /// <summary>
    /// Moves the saved profiles to the waiting list.
    /// </summary>
    /// <param name="context">The context that saved.</param>
    /// <returns>Whether they can be copied now (no transaction is open).</returns>
    private bool Saved(DbContext? context)
    {
        _waiting.AddRange(_saving);
        _saving = [];
        Forget(context);
        Restore(context);
        return context?.Database.CurrentTransaction is null;
    }

    /// <summary>
    /// Writes the waiting profiles that really changed to the organizations' databases; the last sign-ins stay in the
    /// queue.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        var (waiting, tickets) = (_waiting, _tickets);
        _waiting = [];
        _tickets = [];

        // Every profile of such an account in the order of the saves: the last one is the whole of it.
        var changed = waiting.Where(static w => w.Now).Select(static w => w.Profile.Id).ToHashSet();
        if (changed.Count > 0)
        {
            await copy([.. waiting.Where(w => changed.Contains(w.Profile.Id)).Select(static w => w.Profile)], [.. tickets.Where(t => changed.Contains(t.UserId))], cancellationToken);
        }
    }

    /// <summary>
    /// An account's profile before the Identity store attached it.
    /// </summary>
    /// <param name="Profile">The profile, or <see langword="null"/> when the account came detached (copied at once).</param>
    private sealed record Snapshot(MemberProfile? Profile);
}

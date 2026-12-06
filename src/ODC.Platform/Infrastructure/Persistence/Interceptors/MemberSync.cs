using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Keeps the organizations' copies of the accounts (<see cref="Member"/>) up to date: after the master database saved new
/// or changed accounts, their profiles go to the databases of the organizations they work in (<see cref="Tenancy.Members.MemberCopies"/>),
/// each in a scope of its own (so the request's own pending changes there are not saved early). Inside a transaction the
/// copies wait for the commit and are dropped on a rollback. Catches every way an account changes, the Identity managers
/// included. Only real profile changes are copied at once; a change of nothing but the last sign-in (every sign-in) is
/// handed to <paramref name="later"/>, so signing in never waits for the organizations' databases.
/// </summary>
/// <remarks>
/// A failed copy is written again by <see cref="Tenancy.Members.MemberRepairService"/>; a crash between the two saves leaves an
/// old copy until the account changes again, and the seeding repairs the copies of every organization at start.
/// </remarks>
/// <param name="copy">Writes profiles to the organizations' databases now.</param>
/// <param name="later">Queues profiles to be written in the background.</param>
internal sealed class MemberSync(
    Func<IReadOnlyCollection<MemberProfile>, CancellationToken, Task> copy,
    Action<IReadOnlyCollection<MemberProfile>> later) : SaveChangesInterceptor, IDbTransactionInterceptor
{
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

        await organization.SaveChangesAsync(cancellationToken);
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
        _saving = [];
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _saving = [];
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    /// <inheritdoc />
    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
        => FlushAsync(CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        => FlushAsync(cancellationToken);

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
        return context?.Database.CurrentTransaction is null;
    }

    /// <summary>
    /// Writes the waiting profiles to the organizations' databases, or queues them.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        var waiting = _waiting;
        _waiting = [];
        if (waiting.Count == 0)
        {
            return;
        }

        if (waiting.Where(static w => !w.Now).Select(static w => w.Profile).ToList() is { Count: > 0 } deferred)
        {
            later(deferred);
        }

        if (waiting.Where(static w => w.Now).Select(static w => w.Profile).ToList() is { Count: > 0 } current)
        {
            await copy(current, cancellationToken);
        }
    }

    /// <summary>
    /// An account's profile before the Identity store attached it.
    /// </summary>
    /// <param name="Profile">The profile, or <see langword="null"/> when the account came detached (copied at once).</param>
    private sealed record Snapshot(MemberProfile? Profile);
}

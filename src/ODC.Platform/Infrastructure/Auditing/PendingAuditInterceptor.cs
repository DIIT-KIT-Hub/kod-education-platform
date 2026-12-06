using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// Saves the waiting audit entries (<see cref="PendingAudit"/>) with the changes of the database that saves next, in the
/// same transaction (scoped: one per request): an entry of <see cref="AuditTrail.Either"/> goes with whichever saves
/// first, one of a named trail waits for its database. What a platform administrator does in an organization they do not
/// work in (<see cref="OrganizationAccess.Platform"/>) is audited twice: in that organization, and after its save in the
/// platform's trail of the master database with the organization's code in front of the details, so the platform sees
/// every use of its powers even if the organization's trail is lost. While an entry waits, every save of either database
/// records what it changes (<see cref="AuditChanges"/>: the entities before and after), and the first entry written
/// carries the record of the action. Inside a command (<see cref="PendingAudit.Command"/>) nothing that changes data
/// goes unaudited: a save that finds no waiting entry writes one with its own changes — the action of the command's
/// first entry again (a later step of the same action: a rotation's second phase), else
/// <see cref="AuditActions.DataChanged"/> naming the command. The trail is only ever added to, never updated.
/// </summary>
/// <param name="pending">The waiting entries.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="scopes">Creates the scope of the master copy.</param>
/// <param name="currentUser">The signed-in user (the author of an entry the command did not add).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class PendingAuditInterceptor(
    PendingAudit pending,
    OrganizationContext organization,
    IServiceScopeFactory scopes,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    /// <summary>
    /// The entries saved in an organization that the platform's trail still has to get.
    /// </summary>
    private List<AuditEntry> _platform = [];

    /// <summary>
    /// The changes of the save under way (forgotten if it fails).
    /// </summary>
    private List<AuditChange> _saving = [];

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Attach(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Attach(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await CopyToPlatformAsync(cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        CopyToPlatformAsync(CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _platform = [];
        pending.Forget(_saving);
        _saving = [];
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _platform = [];
        pending.Forget(_saving);
        _saving = [];
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    /// <summary>
    /// The platform's copy of an entry written in an organization: the organization's code in front of the details, the
    /// same record of changes.
    /// </summary>
    /// <param name="code">The organization's code.</param>
    /// <param name="entry">The organization's entry.</param>
    /// <returns>The copy.</returns>
    private static AuditEntry CopyFor(string code, AuditEntry entry)
    {
        var copy = new AuditEntry(
            entry.OccurredAt,
            entry.Action,
            entry.UserId,
            entry.UserName,
            entry.EntityType,
            entry.EntityId,
            string.Create(CultureInfo.InvariantCulture, $"[{code}] {entry.Details}"),
            entry.IpAddress);
        copy.RecordChanges(entry.Changes);
        return copy;
    }

    /// <summary>
    /// Cuts a name or a key to the 64 characters of its column (a composite key can be longer).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value, at most 64 characters long.</returns>
    private static string? Fit(string? value) => value is { Length: > 64 } ? value[..64] : value;

    /// <summary>
    /// The entry of a save inside a command that found no waiting entry: a later step of the action the command already
    /// wrote (same action, entity and details), else a change of data naming the command and the first entity changed.
    /// </summary>
    /// <param name="command">The name of the command.</param>
    /// <param name="changes">What the save changes.</param>
    /// <returns>The entry.</returns>
    private AuditEntry Unannounced(string command, List<AuditChange> changes)
    {
        var first = pending.Written;
        return new AuditEntry(
            timeProvider.GetUtcNow(),
            first?.Action ?? AuditActions.DataChanged,
            currentUser.Id ?? first?.UserId,
            currentUser.DisplayName ?? first?.UserName,
            first is null ? Fit(changes[0].Entity) : first.EntityType,
            first is null ? Fit(changes[0].Key) : first.EntityId,
            first?.Details ?? command,
            currentUser.IpAddress);
    }

    /// <summary>
    /// Adds the waiting entries to the context that is saving (and remembers the platform's copies).
    /// </summary>
    /// <param name="context">The context.</param>
    private void Attach(DbContext? context)
    {
        if (context?.Model.FindEntityType(typeof(AuditEntry)) is null)
        {
            return;
        }

        _saving = [];
        List<AuditEntry> entries;
        if (pending.HasEntries)
        {
            _saving = AuditChanges.Describe(context.ChangeTracker);
            pending.Collect(_saving);
            entries = pending.TakeFor(context is OrganizationDbContext ? AuditTrail.Organization : AuditTrail.Platform);
            if (entries.Count == 0)
            {
                return;
            }

            entries[0].RecordChanges(AuditChanges.Write(pending.TakeChanges()));
        }
        else if (pending.Command is { } command && AuditChanges.Describe(context.ChangeTracker) is { Count: > 0 } changes)
        {
            var entry = Unannounced(command, changes);
            entry.RecordChanges(AuditChanges.Write(changes));
            entries = [entry];
        }
        else
        {
            return;
        }

        pending.Written ??= entries[0];
        context.Set<AuditEntry>().AddRange(entries);
        if (context is OrganizationDbContext && organization is { Access: OrganizationAccess.Platform, Current: { } here })
        {
            _platform.AddRange(entries.Select(e => CopyFor(here.Code, e)));
        }
    }

    /// <summary>
    /// Writes the platform's copies after the organization saved its entries.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CopyToPlatformAsync(CancellationToken cancellationToken)
    {
        if (_platform.Count == 0)
        {
            return;
        }

        var copies = _platform;
        _platform = [];
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        master.AuditEntries.AddRange(copies);
        await master.SaveChangesAsync(cancellationToken);
    }
}

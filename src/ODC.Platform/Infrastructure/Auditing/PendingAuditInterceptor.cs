using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// Saves the waiting audit entries (<see cref="PendingAudit"/>) with the changes of the database that saves next, in the
/// same transaction (scoped: one per request): an entry of <see cref="AuditTrail.Either"/> goes with whichever saves
/// first, one of a named trail waits for its database. What a platform administrator does in an organization they do not
/// work in (<see cref="OrganizationAccess.Platform"/>) is audited twice: in that organization, and after its save in the
/// platform's trail of the master database with the organization's code in front of the details, so the platform sees
/// every use of its powers even if the organization's trail is lost. While an entry waits, every save of either database
/// records what it changes (<see cref="AuditChanges"/>: the entities before and after), and the first entry written
/// carries the record of the action.
/// </summary>
/// <param name="pending">The waiting entries.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="scopes">Creates the scope of the master copy.</param>
internal sealed class PendingAuditInterceptor(PendingAudit pending, OrganizationContext organization, IServiceScopeFactory scopes) : SaveChangesInterceptor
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
        if (pending.HasEntries)
        {
            _saving = AuditChanges.Describe(context.ChangeTracker);
            pending.Collect(_saving);
        }

        var entries = pending.TakeFor(context is OrganizationDbContext ? AuditTrail.Organization : AuditTrail.Platform);
        if (entries.Count == 0)
        {
            return;
        }

        entries[0].RecordChanges(AuditChanges.Write(pending.TakeChanges()));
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

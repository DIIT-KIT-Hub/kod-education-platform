using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Backups.Commands.RequestBackup;

/// <summary>
/// Queues a backup: a server makes it in the background (<c>BackupService</c>), however long it takes.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger (the platform's trail).</param>
/// <param name="queue">Wakes the background work.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RequestBackupHandler(MasterDbContext db, ICurrentUser currentUser, IAuditLogger audit, BackupQueue queue, TimeProvider timeProvider) : IRequestHandler<RequestBackupCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(RequestBackupCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = BackupTarget.Platform;
        if (request.OrganizationId is { } id)
        {
            if (await db.Organizations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancellationToken) is not { } organization)
            {
                return Error.NotFound(Texts.T("Організацію не знайдено."));
            }

            if (organization.State is not (OrganizationState.Active or OrganizationState.Suspended))
            {
                return Error.Conflict(Texts.T("Організація саме створюється або видаляється, тому резервну копію зараз не створити."), "backup_unavailable");
            }

            target = new BackupTarget(organization.Id, organization.Code);
        }

        // A run of the operator's command does not count: one that was killed would keep everybody from asking for a day.
        var waiting = await db.BackupRuns.AnyAsync(
            r => r.OrganizationId == target.OrganizationId
                && (r.Outcome == BackupOutcome.Queued || (r.Outcome == BackupOutcome.Running && r.Trigger != BackupTrigger.Operator)),
            cancellationToken);
        if (waiting)
        {
            return InProgress();
        }

        var run = new BackupRun(target.OrganizationId, target.Code, BackupTrigger.Administrator, currentUser.Id, timeProvider.GetUtcNow());
        db.BackupRuns.Add(run);
        if (target.OrganizationId is { } organizationId)
        {
            audit.Add(AuditActions.OrganizationBackupRequested, nameof(Organization), organizationId.ToString(), $"Замовлено резервну копію організації {target.Code}", AuditTrail.Platform);
        }
        else
        {
            audit.Add(AuditActions.PlatformBackupRequested, null, null, "Замовлено резервну копію платформи", AuditTrail.Platform);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // Somebody else asked for the same backup at this very moment.
            audit.Discard();
            db.ChangeTracker.Clear();
            return InProgress();
        }

        queue.Signal();
        return run.Id;
    }

    /// <summary>
    /// The refusal while a backup of the same thing waits or is being made.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error InProgress() => Error.Conflict(Texts.T("Ця резервна копія вже створюється. Дочекайтеся її завершення."), "backup_in_progress");
}

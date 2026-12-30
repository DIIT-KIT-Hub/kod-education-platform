using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Erases the personal data of the applicants of one organization <see cref="AppealOptions.RetentionYears"/> years after
/// their appeals were closed (scoped). The appeals stay for the statistics.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Audits the change.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="options">How long the data is kept.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealRetention(OrganizationDbContext db, AppealDesk desk, IAuditLogger audit, IOptions<AppealOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// The advisory lock of the sweep of an organization's database, so two servers never sweep it together: "ODCAPPLR".
    /// </summary>
    private const long LockKey = 0x4F44_4341_5050_4C52;

    /// <summary>
    /// The most appeals one sweep erases (the next one goes on).
    /// </summary>
    private const int BatchSize = 200;

    /// <summary>
    /// Erases the applicants whose time came.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many.</returns>
    public Task<int> SweepAsync(CancellationToken cancellationToken)
        => ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // An attempt the execution strategy repeats begins anew.
                db.DiscardChanges();
                audit.Discard();
                if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"").SingleAsync(ct))
                {
                    return 0;
                }

                var now = timeProvider.GetUtcNow();
                var before = now.AddYears(-options.Value.RetentionYears);
                var due = await db.Appeals
                    .Include(static a => a.Actions)
                    .Where(a => a.ErasedAt == null && a.ClosedAt != null && a.ClosedAt < before)
                    .OrderBy(static a => a.ClosedAt)
                    .ThenBy(static a => a.Id)
                    .Take(BatchSize)
                    .ToListAsync(ct);
                foreach (var appeal in due)
                {
                    appeal.Erase(null, now);
                    desk.Record(AuditActions.AppealApplicantErased, appeal);
                }

                await db.SaveChangesAsync(ct);
                if (due.Count > 0)
                {
                    // A file prepared before may still name them.
                    await PreparedFiles.ExpireAllAsync(db, ct);
                }

                return due.Count;
            },
            cancellationToken);
}

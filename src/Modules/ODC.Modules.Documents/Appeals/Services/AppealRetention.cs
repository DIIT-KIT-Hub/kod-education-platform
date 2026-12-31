using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Erases the personal data of the applicants of one organization <see cref="AppealOptions.RetentionYears"/> years after
/// their appeals were closed (scoped). The appeals stay for the statistics. One a legal hold covers waits until it is lifted.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Audits the change.</param>
/// <param name="holds">The legal holds in force.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="options">How long the data is kept.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealRetention(OrganizationDbContext db, AppealDesk desk, LegalHolds holds, IAuditLogger audit, IOptions<AppealOptions> options, TimeProvider timeProvider)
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
    /// The appeals a legal hold covers: it stands on their answer, on a received document of theirs or on the case of either,
    /// so what they say may be asked for (review R5-E04).
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="holds">The legal holds in force.</param>
    /// <returns>The identifiers of the appeals.</returns>
    public static IQueryable<Guid> HeldAppeals(OrganizationDbContext db, LegalHolds holds)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(holds);
        var held = holds.HeldDocuments();
        return db.Appeals
            .Where(a => (a.AnswerDocumentId != null && held.Contains(a.AnswerDocumentId.Value)) || a.Files.Any(f => held.Contains(f.DocumentId)))
            .Select(static a => a.Id);
    }

    /// <summary>
    /// Erases the applicants whose time came.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var erased = await EraseDueAsync(cancellationToken);
        if (erased > 0)
        {
            // A file prepared before may still name them; after the commit, since one made until then read the former name
            // (review R5-F06). The applicants are erased already: this is not given up with the service.
            await PreparedFiles.ExpireAllAsync(db, CancellationToken.None);
        }

        return erased;
    }

    /// <summary>
    /// Erases a batch of the applicants whose time came.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many.</returns>
    private Task<int> EraseDueAsync(CancellationToken cancellationToken)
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
                var held = HeldAppeals(db, holds);
                var due = await db.Appeals
                    .Include(static a => a.Actions)
                    .Where(a => a.ErasedAt == null && a.ClosedAt != null && a.ClosedAt < before && !held.Contains(a.Id))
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
                return due.Count;
            },
            cancellationToken);
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The life of the files a person kept after they leave the organization (review R3-T04): their departure schedules
/// the deletion <see cref="SignedFilesOptions.RetentionDaysAfterDeparture"/> days later (nobody else may open them, so
/// they would otherwise hold the quota forever); the sweep deletes what is due with its stored files and audits it, and
/// keeps the files of a person who got a position there again.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="cleanup">Removes the stored files.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="options">The signing settings.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignedFileRetention(
    OrganizationDbContext db,
    SignedFileCleanup cleanup,
    IAuditLogger audit,
    IOptions<SigningOptions> options,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The advisory lock of the sweep of an organization's database, so two servers never sweep it together:
    /// "ODCSIGNR".
    /// </summary>
    private const long LockKey = 0x4F44_4353_4947_4E52;

    /// <summary>
    /// The most files one sweep deletes (the next one goes on).
    /// </summary>
    private const int Batch = 200;

    /// <summary>
    /// Schedules the deletion of the files of a person who left (no position there any more); a second delivery of
    /// the departure changes nothing.
    /// </summary>
    /// <param name="ownerId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were scheduled.</returns>
    public async Task<int> ScheduleAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        if (await db.StaffPositions.AnyAsync(p => p.UserId == ownerId, cancellationToken))
        {
            return 0;
        }

        var files = await db.SignedFiles.Where(f => f.OwnerId == ownerId && f.RemoveAfter == null).ToListAsync(cancellationToken);
        var at = timeProvider.GetUtcNow() + options.Value.SignedFiles.RetentionAfterDeparture();
        foreach (var file in files)
        {
            file.ScheduleRemoval(at);
        }

        if (files.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return files.Count;
    }

    /// <summary>
    /// Keeps the files of people who got a position again and deletes the files whose time came, with their stored
    /// files (after the save) and an audit entry each. Another server sweeping the same database meanwhile makes this
    /// one do nothing.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        // Cancelled after the commit the rows would be gone and their files left: a sweep begun goes on to its end.
        cancellationToken.ThrowIfCancellationRequested();
        var keys = new List<string>();
        var deleted = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // An attempt the execution strategy repeats adds its entries anew (review R2-Z02).
                keys.Clear();
                audit.Discard();
                if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"").SingleAsync(ct))
                {
                    return 0;
                }

                var returned = await db.SignedFiles
                    .Where(f => f.RemoveAfter != null && db.StaffPositions.Any(p => p.UserId == f.OwnerId))
                    .ToListAsync(ct);
                foreach (var file in returned)
                {
                    file.KeepAgain();
                }

                var now = timeProvider.GetUtcNow();
                var due = await db.SignedFiles
                    .Include(static f => f.Originals)
                    .Where(f => f.RemoveAfter <= now && !db.StaffPositions.Any(p => p.UserId == f.OwnerId))
                    .OrderBy(static f => f.RemoveAfter)
                    .ThenBy(static f => f.Id)
                    .Take(Batch)
                    .ToListAsync(ct);
                foreach (var file in due)
                {
                    keys.AddRange(file.StorageKeys());
                    db.SignedFiles.Remove(file);

                    // The identifier and the shape only: the file names are masked in the record of changes and stay out
                    // of the details too (review R4-T04).
                    audit.Add(AuditActions.SignedFileExpired, nameof(SignedFile), file.Id.ToString(), $"Файлів: {file.FileCount}; {file.Format}");
                }

                await db.SaveChangesAsync(ct);
                return due.Count;
            },
            CancellationToken.None);

        await cleanup.DeleteAsync(keys);
        return deleted;
    }
}

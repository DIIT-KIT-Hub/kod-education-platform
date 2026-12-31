using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Takes away what the jobs of an organization no longer need: prepared files and reports whose time is over, given files
/// nobody confirmed, and in the end the rows. A file is deleted before the row forgets it, so nothing is left behind.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="files">The private files.</param>
/// <param name="store">The queue.</param>
/// <param name="options">The settings.</param>
internal sealed class JobHygiene(OrganizationDbContext db, IFileStorage files, JobStore store, IOptions<JobOptions> options)
{
    /// <summary>
    /// How many jobs one round deletes the files of.
    /// </summary>
    private const int FilesPerRound = 500;

    /// <summary>
    /// Takes the prepared files and the reports of an organization away, whoever ordered them, before their time: somebody
    /// was erased, and any of them may name that person. What is being prepared now is prepared again.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task ExpireEverythingAsync(OrganizationDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        await ExpireAsync(db.Set<BackgroundJob>().Where(static j => j.State == JobState.AwaitingConfirmation || (j.State == JobState.Succeeded && j.Direction == JobDirection.Export)), cancellationToken);
        await ForgetReportsAsync(db.Set<BackgroundJob>().Where(static j => j.State == JobState.Succeeded && j.Direction == JobDirection.Import), cancellationToken);

        // Why an import failed may quote an address of its file, and the name of a file may be a person's (review R12-F06). A
        // file that still waits for its deletion keeps an empty name: the row of a file has one.
        await db.Set<BackgroundJob>()
            .Where(static j => j.Direction == JobDirection.Import && (j.Error != null || j.SourceName != null))
            .Where(static j => j.State != JobState.Queued && j.State != JobState.Running)
            .ExecuteUpdateAsync(
                static s => s.SetProperty(static j => j.Error, (string?)null)
                    .SetProperty(static j => j.SourceName, static j => j.SourceStorageKey == null ? null : string.Empty),
                cancellationToken);
        await db.Set<BackgroundJob>()
            .Where(static j => j.State == JobState.Running && j.ConfirmedAt == null)
            .ExecuteUpdateAsync(
                static s => s.SetProperty(static j => j.State, JobState.Queued)
                    .SetProperty(static j => j.Attempts, static j => j.Attempts > 0 ? j.Attempts - 1 : 0)
                    .SetProperty(static j => j.LeaseToken, (Guid?)null)
                    .SetProperty(static j => j.LeasedUntil, (DateTimeOffset?)null),
                cancellationToken);
    }

    /// <summary>
    /// Ends the jobs of people who left the organization or were erased: the unfinished ones are given up, the files and
    /// reports of the others go.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="people">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task CloseOfAsync(OrganizationDbContext db, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(people);
        var theirs = db.Set<BackgroundJob>().Where(j => people.Contains(j.RequestedById));
        await ExpireAsync(theirs.Where(static j => j.State == JobState.Succeeded && j.Direction == JobDirection.Export), cancellationToken);
        await ForgetReportsAsync(theirs.Where(static j => j.State == JobState.Succeeded && j.Direction == JobDirection.Import), cancellationToken);

        // A running one loses its lease with this: its worker finds out at the next renewal and throws its work away. An import
        // being saved is left to its worker: broken off between its two databases, it would never be finished, and the row
        // would say "cancelled" of data that is there. Its report goes with its time.
        await theirs.Where(static j => j.State == JobState.Queued || (j.State == JobState.Running && j.ConfirmedAt == null) || j.State == JobState.AwaitingConfirmation)
            .ExecuteUpdateAsync(
                static s => s.SetProperty(static j => j.State, JobState.Cancelled)
                    .SetProperty(static j => j.LeaseToken, (Guid?)null)
                    .SetProperty(static j => j.LeasedUntil, (DateTimeOffset?)null)
                    .SetProperty(static j => j.Parameters, string.Empty)
                    .SetProperty(static j => j.OrderSeal, string.Empty)
                    .SetProperty(static j => j.ConfirmationSeal, (string?)null)
                    .SetProperty(static j => j.Report, (string?)null)
                    .SetProperty(static j => j.ExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(static j => j.FinishedAt, static j => j.FinishedAt ?? j.CreatedAt),
                cancellationToken);
    }

    /// <summary>
    /// Takes away everything whose time is over.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task TidyAsync(CancellationToken cancellationToken)
    {
        var now = await store.NowAsync(cancellationToken);
        var over = db.Set<BackgroundJob>().Where(j => j.ExpiresAt != null && j.ExpiresAt <= now);
        await ExpireAsync(over.Where(static j => j.State == JobState.AwaitingConfirmation || (j.State == JobState.Succeeded && j.Direction == JobDirection.Export)), cancellationToken);
        await ForgetReportsAsync(over.Where(static j => j.State == JobState.Succeeded && j.Direction == JobDirection.Import), cancellationToken);
        await DeleteFilesAsync(null, cancellationToken);
        var oldest = now - TimeSpan.FromDays(options.Value.RetentionDays);
        await db.Set<BackgroundJob>()
            .Where(j => j.FinishedAt != null && j.FinishedAt < oldest && j.SourceStorageKey == null && j.ResultStorageKey == null)
            .Where(static j => j.State != JobState.Queued && j.State != JobState.Running && j.State != JobState.AwaitingConfirmation)
            .OrderBy(static j => j.FinishedAt)
            .ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
    }

    /// <summary>
    /// Deletes the files of ended jobs: the given one of every ended import, the prepared one of an export that expired.
    /// </summary>
    /// <param name="jobId">Only this job, or <see langword="null"/> for all of them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task DeleteFilesAsync(Guid? jobId, CancellationToken cancellationToken)
    {
        var ended = await db.Set<BackgroundJob>().AsNoTracking()
            .Where(j => jobId == null || j.Id == jobId)
            .Where(static j => (j.SourceStorageKey != null && (j.State == JobState.Succeeded || j.State == JobState.Failed || j.State == JobState.Cancelled || j.State == JobState.Expired))
                || (j.ResultStorageKey != null && (j.State == JobState.Failed || j.State == JobState.Cancelled || j.State == JobState.Expired)))
            .OrderBy(static j => j.Id)
            .Take(FilesPerRound)
            .Select(static j => new { j.Id, j.SourceStorageKey, j.ResultStorageKey })
            .ToListAsync(cancellationToken);
        foreach (var job in ended)
        {
            foreach (var key in new[] { job.SourceStorageKey, job.ResultStorageKey }.Where(JobFileReferences.IsOwn))
            {
                await files.DeleteAsync(key!, cancellationToken);
            }

            await db.Set<BackgroundJob>()
                .Where(j => j.Id == job.Id)
                .ExecuteUpdateAsync(static s => s.SetProperty(static j => j.SourceStorageKey, (string?)null).SetProperty(static j => j.ResultStorageKey, (string?)null), cancellationToken);
        }
    }

    /// <summary>
    /// Expires jobs: their files are deleted by the next round.
    /// </summary>
    /// <param name="jobs">The jobs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many.</returns>
    private static Task<int> ExpireAsync(IQueryable<BackgroundJob> jobs, CancellationToken cancellationToken)
        => jobs.ExecuteUpdateAsync(
            static s => s.SetProperty(static j => j.State, JobState.Expired)
                .SetProperty(static j => j.Parameters, string.Empty)
                .SetProperty(static j => j.OrderSeal, string.Empty)
                .SetProperty(static j => j.ResultSeal, (string?)null)
                .SetProperty(static j => j.Report, (string?)null)
                .SetProperty(static j => j.ExpiresAt, (DateTimeOffset?)null),
            cancellationToken);

    /// <summary>
    /// Forgets the reports of saved imports; that they were saved stays.
    /// </summary>
    /// <param name="jobs">The jobs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many.</returns>
    private static Task<int> ForgetReportsAsync(IQueryable<BackgroundJob> jobs, CancellationToken cancellationToken)
        => jobs.ExecuteUpdateAsync(
            static s => s.SetProperty(static j => j.Report, (string?)null).SetProperty(static j => j.ExpiresAt, (DateTimeOffset?)null),
            cancellationToken);
}

using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// A person's own exports and imports in the organization of the request. Nobody sees another person's, whatever their
/// permissions: such a job is not found.
/// </summary>
public interface IJobDesk
{
    /// <summary>
    /// Lists one's own jobs, the newest first.
    /// </summary>
    /// <param name="direction">Only exports or only imports.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The jobs.</returns>
    Task<PagedResult<JobDto>> ListAsync(JobDirection? direction, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// Finds one's own job with its report.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or 404.</returns>
    Task<Result<JobDto>> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Counts one's own exports or imports that ended and were not seen yet.
    /// </summary>
    /// <param name="direction">Which of them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their number.</returns>
    Task<int> CountUnseenAsync(JobDirection direction, CancellationToken cancellationToken);

    /// <summary>
    /// Marks ended jobs of one's own as seen; any other one is passed over.
    /// </summary>
    /// <param name="ids">The jobs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task MarkSeenAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Confirms a checked import: a worker saves it.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or the refusal.</returns>
    Task<Result<JobDto>> ConfirmAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Gives up an unfinished job, or deletes the file and the report of a finished one.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<Result> RemoveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Opens the prepared file, when its owner still has the rights it was made with.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the refusal (<c>job_rights_changed</c>, <c>job_file_unavailable</c>).</returns>
    Task<Result<DownloadableFile>> OpenFileAsync(Guid id, CancellationToken cancellationToken);
}

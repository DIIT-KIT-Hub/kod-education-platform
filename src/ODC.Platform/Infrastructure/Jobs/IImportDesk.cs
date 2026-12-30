using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Takes the file of an import: everything cheap is checked while its owner waits, and a worker reads the file itself.
/// </summary>
public interface IImportDesk
{
    /// <summary>
    /// Takes a file and orders its check. Nothing is saved before the person has read the report and confirmed the import
    /// (<see cref="IJobDesk.ConfirmAsync"/>).
    /// </summary>
    /// <param name="kind">The kind of the import.</param>
    /// <param name="upload">The file; its content must be seekable.</param>
    /// <param name="options">The choices made beside the file.</param>
    /// <param name="requestKey">The key of the request: a repeated one answers with the job it ordered first.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or the refusal (<c>step_up_required</c> when the kind asks for a fresh confirmation).</returns>
    Task<Result<JobDto>> OrderAsync(string kind, FileUpload upload, IReadOnlyDictionary<string, string> options, Guid? requestKey, CancellationToken cancellationToken);
}

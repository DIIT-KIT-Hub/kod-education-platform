using ODC.Platform.Shared.Auditing;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Shared.Files;

/// <summary>
/// Looks for malware in a file a person sent, before it is processed or stored: the port the shared services of the
/// platform call (the infrastructure answers it with its upload scan, which the modules call themselves).
/// </summary>
public interface IUploadScan
{
    /// <summary>
    /// Scans an upload and leaves its stream where it was.
    /// </summary>
    /// <param name="upload">The uploaded file (seekable).</param>
    /// <param name="kind">What is uploaded: a constant of the upload path, for the log and the audit trail.</param>
    /// <param name="trail">The trail of the place the file goes to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why the file must not be stored, or <see langword="null"/> when it may be.</returns>
    Task<Error?> RefuseAsync(FileUpload upload, string kind, AuditTrail trail, CancellationToken cancellationToken);
}

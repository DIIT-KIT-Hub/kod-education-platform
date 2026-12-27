using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Queries.ReadNewFile;

/// <summary>
/// Reads the file.
/// </summary>
/// <param name="uploads">Checks and reads the file.</param>
internal sealed class ReadNewFileHandler(CaptureUploads uploads) : IRequestHandler<ReadNewFileQuery, Result<CaptureDto>>
{
    /// <inheritdoc />
    public Task<Result<CaptureDto>> HandleAsync(ReadNewFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return uploads.ReadAsync(request.File, request.Recognize, latest: null, cancellationToken);
    }
}

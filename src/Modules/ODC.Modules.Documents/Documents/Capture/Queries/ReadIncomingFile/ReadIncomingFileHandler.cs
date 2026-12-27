using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Queries.ReadIncomingFile;

/// <summary>
/// Reads the file. A received document is not dated later than today, in Kyiv.
/// </summary>
/// <param name="uploads">Checks and reads the file.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ReadIncomingFileHandler(CaptureUploads uploads, TimeProvider timeProvider) : IRequestHandler<ReadIncomingFileQuery, Result<CaptureDto>>
{
    /// <inheritdoc />
    public Task<Result<CaptureDto>> HandleAsync(ReadIncomingFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return uploads.ReadAsync(request.File, request.Recognize, DeadlineRules.DayOf(timeProvider.GetUtcNow()), cancellationToken);
    }
}

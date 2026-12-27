using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Queries.ReadIncomingFile;

/// <summary>
/// <c>POST /api/v1/incoming-documents/readings</c>.
/// </summary>
internal sealed class ReadIncomingFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("readings", HandleAsync)
            .RequireRateLimiting(CaptureRateLimitPolicies.Captures)
            .LimitRequestSize(DocumentFileRules.MaxDocumentRequestSize)
            .WorksWhileReadOnly("a read: proposals from a file that is not kept");

    /// <summary>
    /// Reads a received file and proposes values for its registration. Nothing is saved (multipart form with the file).
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="recognize">Whether the words of a scan are to be recognized now.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The proposals; an unreadable file is an answer with its state.</returns>
    private static async Task<Results<Ok<CaptureDto>, ProblemHttpResult>> HandleAsync(
        IFormFile file,
        [FromForm] bool? recognize,
        IRequestHandler<ReadIncomingFileQuery, Result<CaptureDto>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        return (await handler.HandleAsync(new ReadIncomingFileQuery(new FileUpload(content, file.FileName, file.ContentType, file.Length), recognize ?? false), cancellationToken)).ToOk();
    }
}

using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentCapture;

/// <summary>
/// <c>GET /api/v1/documents/{id}/capture</c>.
/// </summary>
internal sealed class GetDocumentCaptureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/capture", HandleAsync).RequireRateLimiting(CaptureRateLimitPolicies.Captures);

    /// <summary>
    /// Reads the file of a saved document and proposes values for its card, to its author and to whoever registers it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="recognize">Whether the words of a scan are to be recognized now.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The proposals; an unreadable file is an answer with its state.</returns>
    private static async Task<Results<Ok<CaptureDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        bool? recognize,
        IRequestHandler<GetDocumentCaptureQuery, Result<CaptureDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentCaptureQuery(id, recognize ?? false), cancellationToken)).ToOk();
}

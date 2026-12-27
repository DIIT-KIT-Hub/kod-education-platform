using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentChecks;

/// <summary>
/// <c>GET /api/v1/documents/{id}/checks</c>.
/// </summary>
internal sealed class GetDocumentChecksEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/checks", HandleAsync).RequireRateLimiting(CaptureRateLimitPolicies.Captures);

    /// <summary>
    /// Looks for the requisites of a document in its text and compares it with its contracts, for its author and whoever manages it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was looked for and what it came to.</returns>
    private static async Task<Results<Ok<DocumentChecksDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentChecksQuery, Result<DocumentChecksDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentChecksQuery(id), cancellationToken)).ToOk();
}

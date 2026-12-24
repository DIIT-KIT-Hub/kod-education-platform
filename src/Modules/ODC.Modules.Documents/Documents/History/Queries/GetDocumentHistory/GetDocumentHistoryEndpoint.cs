using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;

/// <summary>
/// <c>GET /api/v1/documents/{id}/history</c>.
/// </summary>
internal sealed class GetDocumentHistoryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/history", HandleAsync);

    /// <summary>
    /// Returns the history of a document, the newest event first. A person who sees the document only as its participant
    /// reads the sending, the signatures, the refusals and the completion since they were put on the route.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The events.</returns>
    private static async Task<Results<Ok<DocumentHistoryDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentHistoryQuery, Result<DocumentHistoryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentHistoryQuery(id), cancellationToken)).ToOk();
}

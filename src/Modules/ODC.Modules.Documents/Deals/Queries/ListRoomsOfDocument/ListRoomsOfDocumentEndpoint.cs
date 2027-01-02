using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListRoomsOfDocument;

/// <summary>
/// <c>GET /api/v1/documents/{id}/deal-rooms</c>.
/// </summary>
internal sealed class ListRoomsOfDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/deal-rooms", HandleAsync);

    /// <summary>
    /// Lists the deal rooms a document lies in that the user opens; whoever manages the document is told of every one, since
    /// its members read the document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rooms.</returns>
    private static async Task<Results<Ok<IReadOnlyList<DocumentDealRoomDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListRoomsOfDocumentQuery, Result<IReadOnlyList<DocumentDealRoomDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListRoomsOfDocumentQuery(id), cancellationToken)).ToOk();
}

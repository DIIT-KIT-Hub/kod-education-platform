using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocuments;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}/documents</c>.
/// </summary>
internal sealed class ListDealRoomDocumentsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/documents", HandleAsync);

    /// <summary>
    /// Lists the documents of a deal room the user sees, in the order of the room, each as it was last sent to them.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents.</returns>
    private static async Task<Results<Ok<DealRoomDocumentsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListDealRoomDocumentsQuery, Result<DealRoomDocumentsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListDealRoomDocumentsQuery(id), cancellationToken)).ToOk();
}

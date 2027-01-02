using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomOffers;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}/offers</c>.
/// </summary>
internal sealed class ListDealRoomOffersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/offers", HandleAsync);

    /// <summary>
    /// Lists the files offered in a deal room: every one that waits and the newest 100 decisions. Only the leads and the one who
    /// offered a file may download it.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files.</returns>
    private static async Task<Results<Ok<DealRoomOffersDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListDealRoomOffersQuery, Result<DealRoomOffersDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListDealRoomOffersQuery(id), cancellationToken)).ToOk();
}

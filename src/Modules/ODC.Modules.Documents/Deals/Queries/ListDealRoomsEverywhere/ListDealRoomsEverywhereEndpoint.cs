using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomsEverywhere;

/// <summary>
/// <c>GET /api/v1/deal-rooms/everywhere</c>.
/// </summary>
internal sealed class ListDealRoomsEverywhereEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("everywhere", HandleAsync);

    /// <summary>
    /// Lists the deal rooms the user is in, in every organization they work or take part in, the latest activity first (at
    /// most 200). An organization that does not answer is left out.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rooms.</returns>
    private static async Task<Ok<IReadOnlyList<DealRoomPlaceDto>>> HandleAsync(
        IRequestHandler<ListDealRoomsEverywhereQuery, IReadOnlyList<DealRoomPlaceDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListDealRoomsEverywhereQuery(), cancellationToken));
}

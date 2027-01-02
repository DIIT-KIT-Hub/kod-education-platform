using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRooms;

/// <summary>
/// <c>GET /api/v1/deal-rooms</c>.
/// </summary>
internal sealed class ListDealRoomsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the deal rooms the user is in, and for whoever keeps deals those of their units too.
    /// </summary>
    /// <param name="query">The search, filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<DealRoomListItemDto>>> HandleAsync(
        [AsParameters] ListDealRoomsQuery query,
        IRequestHandler<ListDealRoomsQuery, PagedResult<DealRoomListItemDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}

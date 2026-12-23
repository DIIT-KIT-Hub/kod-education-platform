using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// <c>GET /api/v1/tickets/mine</c>.
/// </summary>
internal sealed class ListMyTicketsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("mine", HandleAsync);

    /// <summary>
    /// Lists the requests of the current user.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<TicketListItemDto>>> HandleAsync(
        [AsParameters] ListMyTicketsQuery query,
        IRequestHandler<ListMyTicketsQuery, PagedResult<TicketListItemDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}

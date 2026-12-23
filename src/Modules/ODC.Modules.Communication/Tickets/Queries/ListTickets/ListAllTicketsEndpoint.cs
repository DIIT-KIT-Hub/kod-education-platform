using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// <c>GET /api/v1/tickets</c>.
/// </summary>
internal sealed class ListAllTicketsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Tickets.Manage);

    /// <summary>
    /// Lists the requests of all users.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<TicketListItemDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListAllTicketsQuery query,
        IRequestHandler<ListAllTicketsQuery, Result<PagedResult<TicketListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}

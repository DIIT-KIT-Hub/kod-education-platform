using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// <c>GET /api/v1/tickets/mine</c>, <c>GET /api/v1/tickets</c> and <c>GET /api/v1/tickets/handlers</c>.
/// </summary>
internal sealed class ListTicketsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var tickets = TicketService.MapTickets(api);
        tickets.MapGet("mine", ListMineAsync);
        tickets.MapGet(string.Empty, ListAllAsync).RequirePermission(Permissions.Tickets.Manage);
        tickets.MapGet("handlers", ListHandlersAsync).RequirePermission(Permissions.Tickets.Manage);
    }

    /// <summary>
    /// Lists the requests of the current user.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<TicketListItemDto>>> ListMineAsync(
        [AsParameters] ListMyTicketsQuery query,
        IRequestHandler<ListMyTicketsQuery, PagedResult<TicketListItemDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));

    /// <summary>
    /// Lists the requests of all users.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<TicketListItemDto>>, ProblemHttpResult>> ListAllAsync(
        [AsParameters] ListAllTicketsQuery query,
        IRequestHandler<ListAllTicketsQuery, Result<PagedResult<TicketListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Lists the people who handle requests.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserRefDto>>, ProblemHttpResult>> ListHandlersAsync(
        IRequestHandler<ListTicketHandlersQuery, Result<IReadOnlyList<UserRefDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListTicketHandlersQuery(), cancellationToken)).ToOk();
}

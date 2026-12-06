using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Models;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// <c>GET /api/v1/tickets/mine</c>, <c>GET /api/v1/tickets</c> and <c>GET /api/v1/tickets/handlers</c>.
/// </summary>
internal sealed class ListTicketsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var tickets = TicketDesk.MapTickets(api);
        tickets.MapGet("mine", MineAsync);
        tickets.MapGet(string.Empty, AllAsync).RequirePermission(Permissions.Tickets.Manage);
        tickets.MapGet("handlers", HandlersAsync).RequirePermission(Permissions.Tickets.Manage);
    }

    /// <summary>
    /// Lists the requests of the current user.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<TicketListItem>>> MineAsync(
        [AsParameters] ListMyTicketsQuery query,
        IRequestHandler<ListMyTicketsQuery, PagedResult<TicketListItem>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));

    /// <summary>
    /// Lists the requests of all users.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<TicketListItem>>, ProblemHttpResult>> AllAsync(
        [AsParameters] ListAllTicketsQuery query,
        IRequestHandler<ListAllTicketsQuery, Result<PagedResult<TicketListItem>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Lists the people who handle requests.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserRef>>, ProblemHttpResult>> HandlersAsync(
        IRequestHandler<ListTicketHandlersQuery, Result<IReadOnlyList<UserRef>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListTicketHandlersQuery(), cancellationToken)).ToOk();
}

using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// <c>GET /api/v1/tickets/handlers</c>.
/// </summary>
internal sealed class ListTicketHandlersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("handlers", HandleAsync)
            .RequirePermission(Permissions.Tickets.Manage);

    /// <summary>
    /// Lists the people who handle requests.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserRefDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListTicketHandlersQuery, Result<IReadOnlyList<UserRefDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListTicketHandlersQuery(), cancellationToken)).ToOk();
}

using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;

/// <summary>
/// <c>PUT /api/v1/tickets/{id}/status</c>.
/// </summary>
internal sealed class ChangeTicketStatusEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => TicketService.MapTickets(api).MapPut("{id:guid}/status", HandleAsync);

    /// <summary>
    /// Changes the state of a request (a handler; the author may close their own).
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="status">The new state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        TicketStatusRequestDto status,
        IRequestHandler<ChangeTicketStatusCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ChangeTicketStatusCommand(id, status.Status), cancellationToken)).ToNoContent();
}

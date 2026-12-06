using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.Tickets.Commands.AssignTicket;

/// <summary>
/// <c>PUT /api/v1/tickets/{id}/assignee</c>.
/// </summary>
internal sealed class AssignTicketEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => TicketService.MapTickets(api).MapPut("{id:guid}/assignee", HandleAsync).RequirePermission(Permissions.Tickets.Manage);

    /// <summary>
    /// Assigns a request to a handler or releases it.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="assignee">The handler.</param>
    /// <param name="handler">The handler of the command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        TicketAssigneeRequestDto assignee,
        IRequestHandler<AssignTicketCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AssignTicketCommand(id, assignee.AssigneeId), cancellationToken)).ToNoContent();
}

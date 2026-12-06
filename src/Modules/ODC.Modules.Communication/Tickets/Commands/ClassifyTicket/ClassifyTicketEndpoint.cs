using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;

/// <summary>
/// <c>PUT /api/v1/tickets/{id}/classification</c>.
/// </summary>
internal sealed class ClassifyTicketEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => TicketService.MapTickets(api).MapPut("{id:guid}/classification", HandleAsync).RequirePermission(Permissions.Tickets.Manage);

    /// <summary>
    /// Changes the category and the priority of a request.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="classification">The category and priority.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        TicketClassificationRequestDto classification,
        IRequestHandler<ClassifyTicketCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ClassifyTicketCommand(id, classification.Category, classification.Priority), cancellationToken)).ToNoContent();
}

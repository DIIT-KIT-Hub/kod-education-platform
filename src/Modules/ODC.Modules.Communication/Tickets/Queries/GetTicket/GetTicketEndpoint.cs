using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Tickets.Queries.GetTicket;

/// <summary>
/// <c>GET /api/v1/tickets/{id}</c>.
/// </summary>
internal sealed class GetTicketEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => TicketService.MapTickets(api).MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Gets a request with its history.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The request with its history.</returns>
    private static async Task<Results<Ok<TicketDetailsDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetTicketQuery, Result<TicketDetailsDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetTicketQuery(id), cancellationToken)).ToOk();
}

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.GetTicketHistory;

/// <summary>
/// <c>GET /api/v1/tickets/{id}/messages</c>.
/// </summary>
internal sealed class GetTicketHistoryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/messages", HandleAsync);

    /// <summary>
    /// Gets the entries of the history before the ones the client has: a request answers with the newest hundred.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="before">The oldest entry the client has.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    private static async Task<Results<Ok<TicketHistoryDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [FromQuery] Guid before,
        IRequestHandler<GetTicketHistoryQuery, Result<TicketHistoryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetTicketHistoryQuery(id, before), cancellationToken)).ToOk();
}

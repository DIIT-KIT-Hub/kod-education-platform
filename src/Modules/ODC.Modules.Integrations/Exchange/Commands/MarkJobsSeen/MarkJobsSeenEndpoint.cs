using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.MarkJobsSeen;

/// <summary>
/// <c>POST /api/v1/jobs/seen</c>.
/// </summary>
internal sealed class MarkJobsSeenEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("seen", HandleAsync).WorksWhileReadOnly("a mark of what was read");

    /// <summary>
    /// Marks how one's own exports and imports ended as seen; the menu counts them no longer.
    /// </summary>
    /// <param name="body">The jobs.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(SeenJobsRequestDto body, IRequestHandler<MarkJobsSeenCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkJobsSeenCommand(body.Ids), cancellationToken)).ToNoContent();
}

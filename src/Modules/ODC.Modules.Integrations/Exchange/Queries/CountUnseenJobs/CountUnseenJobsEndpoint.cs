using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.CountUnseenJobs;

/// <summary>
/// <c>GET /api/v1/jobs/unseen</c>.
/// </summary>
internal sealed class CountUnseenJobsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("unseen", HandleAsync);

    /// <summary>
    /// Counts one's own exports and imports that ended and were not seen yet.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the numbers.</returns>
    private static async Task<Results<Ok<UnseenJobsDto>, ProblemHttpResult>> HandleAsync(IRequestHandler<CountUnseenJobsQuery, Result<UnseenJobsDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CountUnseenJobsQuery(), cancellationToken)).ToOk();
}

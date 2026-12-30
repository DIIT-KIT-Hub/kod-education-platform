using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.ListJobs;

/// <summary>
/// <c>GET /api/v1/jobs</c>.
/// </summary>
internal sealed class ListJobsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists one's own exports and imports in this organization, the newest first.
    /// </summary>
    /// <param name="query">The filter and the paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<JobDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListJobsQuery query,
        IRequestHandler<ListJobsQuery, Result<PagedResult<JobDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}

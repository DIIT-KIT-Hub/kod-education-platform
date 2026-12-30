using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.GetJob;

/// <summary>
/// <c>GET /api/v1/jobs/{id}</c>.
/// </summary>
internal sealed class GetJobEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Shows one of one's own exports or imports with its report.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or 404 for one that is not one's own.</returns>
    private static async Task<Results<Ok<JobDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetJobQuery, Result<JobDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetJobQuery(id), cancellationToken)).ToOk();
}

using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.ExportJobProblems;

/// <summary>
/// <c>GET /api/v1/jobs/{id}/problems.xlsx</c>.
/// </summary>
internal sealed class ExportJobProblemsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/problems.xlsx", HandleAsync)
            .RequireRateLimiting(IntegrationRateLimitPolicies.Exchange)
            .WithLongAnswer();

    /// <summary>
    /// Downloads what must be corrected in the file of one of one's own imports, a row for each problem.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The workbook, or 404 when there is nothing to correct.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<ExportJobProblemsQuery, Result<DownloadableFile>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportJobProblemsQuery(id), cancellationToken)).ToFile();
}

using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealReport;

/// <summary>
/// <c>GET /api/v1/appeals/report</c>.
/// </summary>
internal sealed class GetAppealReportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("report", HandleAsync)
            .RequirePermission(Permissions.Appeals.View, Permissions.Appeals.Manage)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Counts the appeals of a period by kind, topic, way, outcome and unit.
    /// </summary>
    /// <param name="from">The first Kyiv day of the registration.</param>
    /// <param name="to">The last one.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<AppealReportDto>, ProblemHttpResult>> HandleAsync(
        DateOnly from,
        DateOnly to,
        IRequestHandler<GetAppealReportQuery, Result<AppealReportDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAppealReportQuery(from, to), cancellationToken)).ToOk();
}

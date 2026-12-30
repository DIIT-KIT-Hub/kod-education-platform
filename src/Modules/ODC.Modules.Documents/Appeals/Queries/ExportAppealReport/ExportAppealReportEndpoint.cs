using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Appeals.Queries.ExportAppealReport;

/// <summary>
/// <c>POST /api/v1/appeals/report-exports</c>.
/// </summary>
internal sealed class ExportAppealReportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("report-exports", HandleAsync)
            .RequirePermission(Permissions.Appeals.View, Permissions.Appeals.Manage)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Writes the report of a period into a file. The background service makes
    /// it; the person finds it among their jobs.
    /// </summary>
    /// <param name="body">What the user entered.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        AppealReportExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportAppealReportQuery(body.Format!.Value, body.From!.Value, body.To!.Value), context, cancellationToken);
}

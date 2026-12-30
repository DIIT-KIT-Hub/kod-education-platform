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
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Writes the report of a period into a file, or, when the request allows it with <c>Prefer: respond-async</c> and the file
    /// takes long, answers 202 with the job that makes it.
    /// </summary>
    /// <param name="body">What the user entered.</param>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        AppealReportExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.AnswerAsync(new ExportAppealReportQuery(body.Format!.Value, body.From!.Value, body.To!.Value), context, cancellationToken);
}

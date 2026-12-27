using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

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
    /// Writes the report of a period into a file.
    /// </summary>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        AppealReportExportRequestDto body,
        IRequestHandler<ExportAppealReportQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportAppealReportQuery(body.Format!.Value, body.From!.Value, body.To!.Value), cancellationToken)).ToFile();
}

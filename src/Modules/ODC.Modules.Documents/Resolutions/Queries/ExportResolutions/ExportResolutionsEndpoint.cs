using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;

/// <summary>
/// <c>POST /api/v1/resolutions/exports</c>.
/// </summary>
internal sealed class ExportResolutionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("exports", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Writes a list of resolutions with its filters into a file. A longer list than a file takes at once (10 000
    /// rows, 2 000 of a PDF) answers 400 <c>export_too_large</c>, or, when the request allows it with
    /// <c>Prefer: respond-async</c>, 202 with the job that makes the file.
    /// </summary>
    /// <param name="export">The format and the filters.</param>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        ResolutionExportRequestDto export,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.AnswerAsync(new ExportResolutionsQuery(export.Format!.Value, export.Scope!.Value, export.State, export.Search), context, cancellationToken);
}

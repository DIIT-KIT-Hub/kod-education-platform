using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// <c>GET /api/v1/user-exports</c>.
/// </summary>
internal sealed class ExportUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Exports users matching the filters (one row per position; XLSX and CSV can be imported). A longer list than a file takes at once
    /// (10 000 rows, 2 000 of a PDF) answers 400 <c>export_too_large</c>, or, when the request allows it with
    /// <c>Prefer: respond-async</c>, 202 with the job that makes the file.
    /// </summary>
    /// <param name="filter">The grid filters.</param>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="format">The file format.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        [AsParameters] UserFilterDto filter,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken,
        ReportFormat format = ReportFormat.Xlsx)
        => desk.AnswerAsync(new ExportUsersQuery(filter, format), context, cancellationToken);
}

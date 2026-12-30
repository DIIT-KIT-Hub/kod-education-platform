using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// <c>POST /api/v1/user-exports</c>.
/// </summary>
internal sealed class ExportUserSearchEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Exports the accounts holding a taxpayer number (platform administrators only). The number comes in the body, never
    /// in the address, which the proxy's log keeps. A longer list than a file takes at once
    /// (10 000 rows, 2 000 of a PDF) answers 400 <c>export_too_large</c>, or, when the request allows it with
    /// <c>Prefer: respond-async</c>, 202 with the job that makes the file.
    /// </summary>
    /// <param name="export">The number with the filters and the format.</param>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        UserExportRequestDto export,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.AnswerAsync(new ExportUsersQuery(export.ToFilter(), export.Format!.Value, export.TaxNumber ?? string.Empty), context, cancellationToken);
}

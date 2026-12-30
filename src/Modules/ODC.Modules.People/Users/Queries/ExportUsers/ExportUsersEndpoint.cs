using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// <c>POST /api/v1/user-exports</c>.
/// </summary>
internal sealed class ExportUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Exports users matching the filters, a row per position; XLSX and CSV can be imported. The filters come in the body,
    /// never in the address, which the proxy's log keeps; only a platform administrator filters by a taxpayer number. The background service makes the file; the person finds
    /// it among their jobs.
    /// </summary>
    /// <param name="export">The filters and the format.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        UserExportRequestDto export,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportUsersQuery(export.ToFilter(), export.Format!.Value, export.TaxNumber), context, cancellationToken);
}

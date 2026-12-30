using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;

/// <summary>
/// <c>POST /api/v1/document-exports</c>.
/// </summary>
internal sealed class ExportDocumentsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Exports the documents of the register the current user sees. The background service makes the file; the person finds
    /// it among their jobs. The filters come in the body, never in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="export">The filters, the sorting and the format.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        DocumentExportRequestDto export,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportDocumentsQuery(export.ToFilter(), export.Format!.Value), context, cancellationToken);
}

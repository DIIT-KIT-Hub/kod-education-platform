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
        => group.MapPost(string.Empty, HandleAsync)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Exports the documents of the register the current user sees. A longer list than a file takes at once (10 000
    /// rows, 2 000 of a PDF) answers 400 <c>export_too_large</c>, or, when the request allows it with
    /// <c>Prefer: respond-async</c>, 202 with the job that makes the file. The filters come in the body, never in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="export">The filters, the sorting and the format.</param>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        DocumentExportRequestDto export,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.AnswerAsync(new ExportDocumentsQuery(export.ToFilter(), export.Format!.Value), context, cancellationToken);
}

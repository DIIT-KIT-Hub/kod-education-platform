using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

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
    /// Exports the documents of the register the current user sees (at most 10 000; more answers 400
    /// <c>export_too_large</c>). The filters come in the body, never in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="export">The filters, the sorting and the format.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        DocumentExportRequestDto export,
        IRequestHandler<ExportDocumentsQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportDocumentsQuery(export.ToFilter(), export.Format!.Value), cancellationToken)).ToFile();
}

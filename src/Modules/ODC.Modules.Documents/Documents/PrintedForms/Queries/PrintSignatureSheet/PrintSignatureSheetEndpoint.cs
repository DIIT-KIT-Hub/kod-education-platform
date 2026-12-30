using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;

/// <summary>
/// <c>GET /api/v1/documents/{id}/sheet.pdf</c>.
/// </summary>
internal sealed class PrintSignatureSheetEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("{id:guid}/sheet.pdf", HandleAsync);

    /// <summary>
    /// Returns the sheet of signatures as a PDF to be printed with the paper copy: the document, who signed, approved and
    /// acknowledged it, and the QR code of its public verification when a code is in force. The signed file is not changed.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="inline">Whether the browser shows the PDF instead of saving it.</param>
    /// <returns>The PDF.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<PrintSignatureSheetQuery, Result<DownloadableFile>> handler,
        HttpResponse response,
        CancellationToken cancellationToken,
        bool inline = false)
        => (await handler.HandleAsync(new PrintSignatureSheetQuery(id), cancellationToken)).ToPrintedFile(response, inline);
}

using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanPdfReport;

/// <summary>
/// <c>GET /api/v1/documents/{id}/import/european-reports/pdf</c>.
/// </summary>
internal sealed class DownloadEuropeanPdfReportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/import/european-reports/pdf", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Pdf)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the PDF report about an imported document, as the tool that knows the trusted lists of the EU wrote it.
    /// </summary>
    /// <param name="id">The document or its annex.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file; 404 when that check was not made.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DownloadEuropeanPdfReportQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadEuropeanPdfReportQuery(id), cancellationToken)).ToFile();
}

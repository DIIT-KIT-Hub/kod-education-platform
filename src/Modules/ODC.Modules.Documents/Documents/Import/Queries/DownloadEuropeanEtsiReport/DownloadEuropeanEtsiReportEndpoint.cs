using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanEtsiReport;

/// <summary>
/// <c>GET /api/v1/documents/{id}/import/european-reports/etsi</c>.
/// </summary>
internal sealed class DownloadEuropeanEtsiReportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/import/european-reports/etsi", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Xml)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the ETSI validation report (XML) about an imported document, as the tool that knows the trusted lists of the EU wrote it.
    /// </summary>
    /// <param name="id">The document or its annex.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file; 404 when that check was not made.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DownloadEuropeanEtsiReportQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadEuropeanEtsiReportQuery(id), cancellationToken)).ToFile();
}

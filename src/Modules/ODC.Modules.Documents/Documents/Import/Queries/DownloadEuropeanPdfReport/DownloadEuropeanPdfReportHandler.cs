using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanPdfReport;

/// <summary>
/// Handles <see cref="DownloadEuropeanPdfReportQuery"/>.
/// </summary>
/// <param name="reports">Opens the reports.</param>
internal sealed class DownloadEuropeanPdfReportHandler(EuropeanReportFiles reports) : IRequestHandler<DownloadEuropeanPdfReportQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public Task<Result<DownloadableFile>> HandleAsync(DownloadEuropeanPdfReportQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return reports.OpenAsync(request.Id, EuropeanReportKind.Pdf, DocumentFileKind.EuropeanPdfReport, cancellationToken);
    }
}

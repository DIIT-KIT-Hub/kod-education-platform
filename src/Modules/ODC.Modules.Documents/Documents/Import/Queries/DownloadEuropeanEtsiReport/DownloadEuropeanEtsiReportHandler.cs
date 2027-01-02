using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanEtsiReport;

/// <summary>
/// Handles <see cref="DownloadEuropeanEtsiReportQuery"/>.
/// </summary>
/// <param name="reports">Opens the reports.</param>
internal sealed class DownloadEuropeanEtsiReportHandler(EuropeanReportFiles reports) : IRequestHandler<DownloadEuropeanEtsiReportQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public Task<Result<DownloadableFile>> HandleAsync(DownloadEuropeanEtsiReportQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return reports.OpenAsync(request.Id, EuropeanReportKind.Etsi, DocumentFileKind.EuropeanEtsiReport, cancellationToken);
    }
}

using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealReport;

/// <summary>
/// Counts the appeals.
/// </summary>
/// <param name="report">The report.</param>
internal sealed class GetAppealReportHandler(AppealReport report) : IRequestHandler<GetAppealReportQuery, Result<AppealReportDto>>
{
    /// <inheritdoc />
    public Task<Result<AppealReportDto>> HandleAsync(GetAppealReportQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return report.BuildAsync(request.From, request.To, cancellationToken);
    }
}

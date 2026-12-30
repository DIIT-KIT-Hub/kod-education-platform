using System.Globalization;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.ExportJobProblems;

/// <summary>
/// Writes the problems of the report, a row each, in the order of the file.
/// </summary>
/// <param name="desk">The person's jobs.</param>
/// <param name="writer">Writes the workbook.</param>
internal sealed class ExportJobProblemsHandler(IJobDesk desk, IReportWriter writer) : IRequestHandler<ExportJobProblemsQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportJobProblemsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var job = await desk.FindAsync(request.Id, cancellationToken);
        if (!job.IsSuccess)
        {
            return job.Error;
        }

        if (job.Value.Report is not { Problems.Count: > 0 } report)
        {
            return Error.NotFound();
        }

        var facts = new ReportFactList()
            .Add(Texts.T("Файл"), job.Value.FileName)
            .Add(Texts.T("Рядків у файлі"), report.Rows.ToString(CultureInfo.CurrentCulture))
            .Items;
        var table = new ReportTable(
            Texts.T("Що виправити у файлі"),
            [
                new ReportColumn(Texts.T("Рядок"), ReportColumnKind.Number, 0.5),
                new ReportColumn(Texts.T("Запис"), Weight: 1.5),
                new ReportColumn(Texts.T("Що виправити"), Weight: 3),
            ],
            [.. report.Problems.Select(static p => new object?[] { p.Row, p.Subject, p.Message })],
            facts);
        return await writer.WriteAsync(table, ReportFormat.Xlsx, "import-problems", cancellationToken);
    }
}

using System.Globalization;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.ExportAppealReport;

/// <summary>
/// Writes the report of a period into a file and audits it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="report">The report.</param>
/// <param name="exports">Reads the list part by part and makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportAppealReportHandler(OrganizationDbContext db, AppealReport report, ReportExports exports, IAuditLogger audit)
    : IRequestHandler<ExportAppealReportQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportAppealReportQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var received = 0;
        return await exports.MakeAsync(
            db,
            request.Format,
            "appeals",
            async (rows, token) =>
            {
                var built = await report.BuildAsync(request.From, request.To, token);
                if (!built.IsSuccess)
                {
                    return built.Error;
                }

                received = built.Value.Total.Received;
                return Compose(built.Value, request, rows);
            },
            _ => audit.Add(
                AuditActions.AppealReportExported,
                details: string.Create(CultureInfo.InvariantCulture, $"період: {request.From:dd.MM.yyyy}–{request.To:dd.MM.yyyy}; звернень: {received}; формат: {request.Format}")),
            cancellationToken);
    }

    /// <summary>
    /// Lays the report out as a table.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="request">The period.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <returns>The table.</returns>
    private static ReportTable Compose(AppealReportDto report, ExportAppealReportQuery request, ReportRows rows)
    {
        ReportColumn[] columns =
        [
            new(Texts.T("Розріз"), Weight: 1.5),
            new(Texts.T("Показник"), Weight: 2),
            new(Texts.T("Надійшло"), ReportColumnKind.Number),
            new(Texts.T("Вчасно"), ReportColumnKind.Number),
            new(Texts.T("Із запізненням"), ReportColumnKind.Number),
            new(Texts.T("Ще в роботі"), ReportColumnKind.Number),
            new(Texts.T("З них прострочено"), ReportColumnKind.Number),
            new(Texts.T("Без розгляду"), ReportColumnKind.Number),
        ];
        rows.Add(LineOf(report.Total.Name, report.Total));
        rows.Add([Texts.T("Колективних"), null, report.Collective, null, null, null, null, null]);
        rows.Add([Texts.T("Повторних"), null, report.Repeated, null, null, null, null, null]);
        foreach (var section in report.Sections)
        {
            foreach (var row in section.Rows)
            {
                rows.Add(LineOf(section.Name, row));
            }
        }

        var facts = new ReportFactList().AddPeriod(Texts.T("Зареєстровано"), request.From, request.To).Items;
        return new ReportTable(Texts.T("Звернення громадян"), columns, rows, facts);
    }

    /// <summary>
    /// Writes a row.
    /// </summary>
    /// <param name="section">The name of its section.</param>
    /// <param name="row">The row.</param>
    /// <returns>The line of the file.</returns>
    private static object?[] LineOf(string section, AppealReportRowDto row)
        => [section, row.Name, row.Received, row.InTime, row.Late, row.Pending, row.Overdue, row.NotConsidered];
}

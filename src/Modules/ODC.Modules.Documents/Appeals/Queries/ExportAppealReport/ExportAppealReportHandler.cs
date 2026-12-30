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
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportAppealReportHandler(OrganizationDbContext db, AppealReport report, ReportLimits limits, IReportWriter writer, IAuditLogger audit)
    : IRequestHandler<ExportAppealReportQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportAppealReportQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Everything is read first, at one moment; the file is written after the read ended.
        var built = await ModelRules.InSnapshotAsync(db, token => report.BuildAsync(request.From, request.To, token), cancellationToken);
        if (!built.IsSuccess)
        {
            return built.Error;
        }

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
        var total = built.Value.Total;
        List<IReadOnlyList<object?>> lines = [LineOf(total.Name, total)];
        lines.Add([Texts.T("Колективних"), null, built.Value.Collective, null, null, null, null, null]);
        lines.Add([Texts.T("Повторних"), null, built.Value.Repeated, null, null, null, null, null]);
        foreach (var section in built.Value.Sections)
        {
            lines.AddRange(section.Rows.Select(r => LineOf(section.Name, r)));
        }

        var max = limits.RowsOf(request.Format);
        if (lines.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
        }

        var facts = new ReportFactList().AddPeriod(Texts.T("Зареєстровано"), request.From, request.To).Items;
        var file = await writer.WriteAsync(new ReportTable(Texts.T("Звернення громадян"), columns, lines, facts), request.Format, "appeals", cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        audit.Add(
            AuditActions.AppealReportExported,
            details: string.Create(CultureInfo.InvariantCulture, $"період: {request.From:dd.MM.yyyy}–{request.To:dd.MM.yyyy}; звернень: {total.Received}; формат: {request.Format}"));
        await db.SaveChangesAsync(cancellationToken);
        return file;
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

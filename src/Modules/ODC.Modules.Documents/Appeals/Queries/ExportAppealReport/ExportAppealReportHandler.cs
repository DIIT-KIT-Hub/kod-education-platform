using System.Globalization;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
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
/// <param name="audit">The audit logger.</param>
internal sealed class ExportAppealReportHandler(OrganizationDbContext db, AppealReport report, IAuditLogger audit)
    : IRequestHandler<ExportAppealReportQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportAppealReportQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var built = await report.BuildAsync(request.From, request.To, cancellationToken);
        if (!built.IsSuccess)
        {
            return built.Error;
        }

        string[] headers =
        [
            Texts.T("Розріз"),
            Texts.T("Показник"),
            Texts.T("Надійшло"),
            Texts.T("Вчасно"),
            Texts.T("Із запізненням"),
            Texts.T("Ще в роботі"),
            Texts.T("З них прострочено"),
            Texts.T("Без розгляду"),
        ];
        var total = built.Value.Total;
        List<IReadOnlyList<string?>> lines = [LineOf(total.Name, total)];
        lines.Add([Texts.T("Колективних"), null, Shown(built.Value.Collective), null, null, null, null, null]);
        lines.Add([Texts.T("Повторних"), null, Shown(built.Value.Repeated), null, null, null, null, null]);
        foreach (var section in built.Value.Sections)
        {
            lines.AddRange(section.Rows.Select(r => LineOf(section.Name, r)));
        }

        var content = RegisterSheet.Write(request.Format, Texts.T("Звернення громадян"), headers, lines);
        audit.Add(
            AuditActions.AppealReportExported,
            details: string.Create(CultureInfo.InvariantCulture, $"період: {request.From:dd.MM.yyyy}–{request.To:dd.MM.yyyy}; звернень: {total.Received}; формат: {request.Format}"));
        await db.SaveChangesAsync(cancellationToken);

        var name = string.Create(CultureInfo.InvariantCulture, $"appeals-{request.From:yyyyMMdd}-{request.To:yyyyMMdd}");
        return request.Format == RegisterFormat.Csv
            ? new DownloadableFile(new MemoryStream(content), $"{name}.csv", "text/csv")
            : new DownloadableFile(new MemoryStream(content), $"{name}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    /// <summary>
    /// Writes a row.
    /// </summary>
    /// <param name="section">The name of its section.</param>
    /// <param name="row">The row.</param>
    /// <returns>The line of the file.</returns>
    private static string?[] LineOf(string section, AppealReportRowDto row)
        => [section, row.Name, Shown(row.Received), Shown(row.InTime), Shown(row.Late), Shown(row.Pending), Shown(row.Overdue), Shown(row.NotConsidered)];

    /// <summary>
    /// Writes a number.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>Its digits.</returns>
    private static string Shown(int value) => value.ToString(CultureInfo.InvariantCulture);
}

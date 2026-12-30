using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;

/// <summary>
/// Writes the journal of the uses of the seal into a file and audits it.
/// </summary>
/// <param name="db">The organization's database (its trail).</param>
/// <param name="journal">The journal.</param>
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportSealUsesHandler(OrganizationDbContext db, SealJournal journal, ReportLimits limits, IReportWriter writer, IAuditLogger audit)
    : IRequestHandler<ExportSealUsesQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportSealUsesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Everything is read first, at one moment; the file is written after the read ended.
        var max = limits.RowsOf(request.Format);
        var table = await ModelRules.InSnapshotAsync(db, token => ReadAsync(request, max, token), cancellationToken);
        if (!table.IsSuccess)
        {
            return table.Error;
        }

        var file = await writer.WriteAsync(table.Value, request.Format, "seal-uses", cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        audit.Add(AuditActions.SealUsesExported, details: Describe(request, table.Value.Rows.Count));
        await db.SaveChangesAsync(cancellationToken);
        return file;
    }

    /// <summary>
    /// Describes an export for the audit trail: how much and by which filters.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="count">The number of the uses.</param>
    /// <returns>The details.</returns>
    private static string Describe(ExportSealUsesQuery request, int count)
    {
        List<string> parts = [string.Create(CultureInfo.InvariantCulture, $"Експортовано записів журналу печатки: {count} ({request.Format})")];
        if (request.From is { } from)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"від: {from:yyyy-MM-dd}"));
        }

        if (request.To is { } to)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"до: {to:yyyy-MM-dd}"));
        }

        if (request.UserId is { } person)
        {
            parts.Add($"особа: {person}");
        }

        return string.Join("; ", parts);
    }

    /// <summary>
    /// Reads the uses of the file.
    /// </summary>
    /// <param name="request">The filters.</param>
    /// <param name="max">The most rows of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(ExportSealUsesQuery request, int max, CancellationToken cancellationToken)
    {
        // One row more than the file takes tells that there are too many, without counting them all.
        var selected = await journal.SelectAsync(request.From, request.To, request.UserId, cancellationToken);
        var found = await selected.Take(max + 1).ToListAsync(cancellationToken);
        if (found.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
        }

        ReportColumn[] columns =
        [
            new(Texts.T("Дата й час"), ReportColumnKind.Moment),
            new(Texts.T("Наклав(ла)")),
            new(Texts.T("Організація в сертифікаті"), Weight: 1.5),
            new(Texts.T("Код ЄДРПОУ"), ReportColumnKind.Code),
            new(Texts.T("Документ"), ReportColumnKind.Code),
            new(Texts.T("Назва"), Weight: 1.5),
            new(Texts.T("Серійний номер сертифіката"), ReportColumnKind.Code, 1.5),
            new(Texts.T("Видавець сертифіката")),
            new(Texts.T("Статус")),
        ];
        List<IReadOnlyList<object?>> rows = [];
        foreach (var use in await journal.DescribeAsync(found, cancellationToken))
        {
            rows.Add([
                use.UsedAt,
                use.UserName,
                use.OrganizationName,
                use.OrganizationCode,
                use.RegistrationNumber,
                use.DocumentTitle,
                use.CertificateSerialNumber,
                use.CertificateIssuer,
                use.IsAnnulled ? Texts.In("seal", "Анульовано") : Texts.In("seal", "Чинна"),
            ]);
        }

        var names = new FilterNames(db, rows.Count > 0);
        var facts = new ReportFactList()
            .AddPeriod(Texts.T("Накладено"), request.From, request.To)
            .Add(Texts.T("Наклав(ла)"), await names.OfPersonAsync(request.UserId, cancellationToken))
            .Items;
        return new ReportTable(Texts.T("Журнал печатки"), columns, rows, facts);
    }
}

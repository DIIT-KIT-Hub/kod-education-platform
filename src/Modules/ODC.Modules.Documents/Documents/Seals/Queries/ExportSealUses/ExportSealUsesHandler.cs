using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;

/// <summary>
/// Writes the journal (at most <see cref="MaxRows"/> uses) through the writer of the register, which neutralizes formulas.
/// An export is audited.
/// </summary>
/// <param name="db">The organization's database (its trail).</param>
/// <param name="journal">The journal.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportSealUsesHandler(OrganizationDbContext db, SealJournal journal, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<ExportSealUsesQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// The most uses in one file.
    /// </summary>
    public const int MaxRows = 10_000;

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportSealUsesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var selected = await journal.SelectAsync(request.From, request.To, request.UserId, cancellationToken);

        // One row more than the file takes tells that there are too many, without counting them all.
        var found = await selected.Take(MaxRows + 1).ToListAsync(cancellationToken);
        if (found.Count > MaxRows)
        {
            return Error.Validation(Texts.T("Знайдено понад {0} записів. Звузьте відбір, щоб експортувати їх частинами.", MaxRows), ExportDocumentsHandler.TooLargeErrorCode);
        }

        var uses = await journal.DescribeAsync(found, cancellationToken);
        string[] headers =
        [
            Texts.T("Дата й час"),
            Texts.T("Наклав(ла)"),
            Texts.T("Організація в сертифікаті"),
            Texts.T("Код ЄДРПОУ"),
            Texts.T("Документ"),
            Texts.T("Назва"),
            Texts.T("Серійний номер сертифіката"),
            Texts.T("Видавець сертифіката"),
            Texts.T("Статус"),
        ];
        var rows = uses.Select(IReadOnlyList<string?> (u) =>
        [
            TimeZoneInfo.ConvertTime(u.UsedAt, KyivTime.Zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
            u.UserName,
            u.OrganizationName,
            u.OrganizationCode,
            u.RegistrationNumber,
            u.DocumentTitle,
            u.CertificateSerialNumber,
            u.CertificateIssuer,
            u.IsAnnulled ? Texts.In("seal", "Анульовано") : Texts.In("seal", "Чинна"),
        ]);
        var content = RegisterSheet.Write(request.Format, Texts.T("Журнал печатки"), headers, rows);
        audit.Add(AuditActions.SealUsesExported, details: Describe(request, uses.Count));
        await db.SaveChangesAsync(cancellationToken);

        var name = string.Create(CultureInfo.InvariantCulture, $"seal-uses-{TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone):yyyyMMdd-HHmm}");
        return request.Format == RegisterFormat.Csv
            ? new DownloadableFile(new MemoryStream(content), $"{name}.csv", "text/csv")
            : new DownloadableFile(new MemoryStream(content), $"{name}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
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
}

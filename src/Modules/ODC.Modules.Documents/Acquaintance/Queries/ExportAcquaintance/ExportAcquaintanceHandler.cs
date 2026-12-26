using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;

/// <summary>
/// Writes the sheet (at most <see cref="AcquaintanceRound.MaxRecipients"/> lines) through the writer of the register, which
/// neutralizes formulas. An export is audited.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportAcquaintanceHandler(OrganizationDbContext db, AcquaintanceDesk desk, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<ExportAcquaintanceQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportAcquaintanceQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindRoundAsync(request.DocumentId, request.RoundId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var document = found.Value.Document;
        var people = await ListAcquaintanceEntriesHandler.Select(db, request.RoundId, request.UnitId, request.State)
            .AsNoTracking()
            .Select(static e => new
            {
                Name = e.Member!.LastName + " " + e.Member.FirstName + (e.Member.MiddleName != null ? " " + e.Member.MiddleName : string.Empty),
                e.Position,
                e.UnitName,
                e.State,
                e.AcknowledgedAt,
                e.FileSha256,
                Serial = e.Signature != null ? e.Signature.CertificateSerialNumber : null,
                Issuer = e.Signature != null ? e.Signature.CertificateIssuer : null,
            })
            .ToListAsync(cancellationToken);
        string[] headers =
        [
            Texts.T("Документ"),
            Texts.T("Працівник"),
            Texts.T("Посада"),
            Texts.T("Підрозділ"),
            Texts.T("Статус"),
            Texts.T("Час ознайомлення"),
            Texts.T("SHA-256 файлу"),
            Texts.T("Серійний номер сертифіката"),
            Texts.T("Видавець сертифіката"),
        ];
        var rows = people.Select(IReadOnlyList<string?> (p) =>
        [
            document.RegistrationNumber,
            p.Name,
            StoredText.Display(p.Position),
            p.UnitName,
            p.State == AcquaintanceEntryState.Acknowledged ? Texts.In("acquaintance-state", "Ознайомлено") : Texts.In("acquaintance-state", "Очікується"),
            p.AcknowledgedAt is { } moment ? TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) : null,
            p.FileSha256,
            p.Serial,
            p.Issuer,
        ]);
        var content = RegisterSheet.Write(request.Format, Texts.T("Ознайомлення"), headers, rows);
        audit.Add(
            AuditActions.AcquaintanceExported,
            nameof(Document),
            document.Id.ToString(),
            string.Create(CultureInfo.InvariantCulture, $"{document.RegistrationNumber}; осіб: {people.Count} ({request.Format})"));
        await db.SaveChangesAsync(cancellationToken);

        var name = string.Create(CultureInfo.InvariantCulture, $"acquaintance-{TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone):yyyyMMdd-HHmm}");
        return request.Format == RegisterFormat.Csv
            ? new DownloadableFile(new MemoryStream(content), $"{name}.csv", "text/csv")
            : new DownloadableFile(new MemoryStream(content), $"{name}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }
}

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;

/// <summary>
/// Writes the people of a round into a file and audits it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportAcquaintanceHandler(OrganizationDbContext db, AcquaintanceDesk desk, ReportLimits limits, IReportWriter writer, IAuditLogger audit)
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

        // Everything is read first, at one moment; the file is written after the read ended.
        var max = limits.RowsOf(request.Format);
        var table = await ModelRules.InSnapshotAsync(db, token => ReadAsync(request, document, max, token), cancellationToken);
        if (!table.IsSuccess)
        {
            return table.Error;
        }

        var file = await writer.WriteAsync(table.Value, request.Format, "acquaintance", cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        audit.Add(
            AuditActions.AcquaintanceExported,
            nameof(Document),
            document.Id.ToString(),
            string.Create(CultureInfo.InvariantCulture, $"{document.RegistrationNumber}; осіб: {table.Value.Rows.Count} ({request.Format})"));
        await db.SaveChangesAsync(cancellationToken);
        return file;
    }

    /// <summary>
    /// The name of a state in the language of the interface.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The name.</returns>
    private static string NameOf(AcquaintanceEntryState state)
        => state == AcquaintanceEntryState.Acknowledged ? Texts.In("acquaintance-state", "Ознайомлено") : Texts.In("acquaintance-state", "Очікується");

    /// <summary>
    /// Reads the people of the file.
    /// </summary>
    /// <param name="request">The round and the filters.</param>
    /// <param name="document">Its document.</param>
    /// <param name="max">The most rows of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(ExportAcquaintanceQuery request, Document document, int max, CancellationToken cancellationToken)
    {
        // One row more than the file takes tells that there are too many, without counting them all.
        var people = await ListAcquaintanceEntriesHandler.Select(db, request.RoundId, request.UnitId, request.State)
            .AsNoTracking()
            .Take(max + 1)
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
        if (people.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
        }

        ReportColumn[] columns =
        [
            new(Texts.T("Документ"), ReportColumnKind.Code),
            new(Texts.T("Працівник"), Weight: 1.5),
            new(Texts.T("Посада")),
            new(Texts.T("Підрозділ")),
            new(Texts.T("Статус")),
            new(Texts.T("Час ознайомлення"), ReportColumnKind.Moment),
            new(Texts.T("SHA-256 файлу"), ReportColumnKind.Code, 1.5),
            new(Texts.T("Серійний номер сертифіката"), ReportColumnKind.Code, 1.5),
            new(Texts.T("Видавець сертифіката")),
        ];
        var rows = people.ConvertAll(IReadOnlyList<object?> (p) =>
        [
            document.RegistrationNumber,
            p.Name,
            StoredText.Display(p.Position),
            p.UnitName,
            NameOf(p.State),
            p.AcknowledgedAt,
            p.FileSha256,
            p.Serial,
            p.Issuer,
        ]);
        var names = new FilterNames(db, rows.Count > 0);
        var facts = new ReportFactList()
            .Add(Texts.T("Документ"), document.RegistrationNumber)
            .Add(Texts.T("Назва"), document.Title)
            .Add(Texts.T("Підрозділ"), await names.OfUnitAsync(request.UnitId, cancellationToken))
            .Add(Texts.T("Статус"), request.State is { } state ? NameOf(state) : null)
            .Items;
        return new ReportTable(Texts.T("Ознайомлення"), columns, rows, facts);
    }
}

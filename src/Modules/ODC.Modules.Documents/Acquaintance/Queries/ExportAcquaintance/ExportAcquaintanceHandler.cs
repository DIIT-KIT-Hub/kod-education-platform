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
/// <param name="exports">Reads the list part by part and makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportAcquaintanceHandler(OrganizationDbContext db, AcquaintanceDesk desk, ReportExports exports, IAuditLogger audit)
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

        return await exports.MakeAsync(
            db,
            request.Format,
            "acquaintance",
            (rows, token) => ReadAsync(request, document, rows, token),
            count => audit.Add(
                AuditActions.AcquaintanceExported,
                nameof(Document),
                document.Id.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"{document.RegistrationNumber}; осіб: {count} ({request.Format})")),
            cancellationToken);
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
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(ExportAcquaintanceQuery request, Document document, ReportRows rows, CancellationToken cancellationToken)
    {
        // A round has 2 000 people at most, so they are read at once.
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
        foreach (var p in people)
        {
            rows.Add([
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
        }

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

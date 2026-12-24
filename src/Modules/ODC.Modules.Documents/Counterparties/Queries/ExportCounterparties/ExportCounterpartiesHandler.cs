using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;

/// <summary>
/// Writes the counterparties of the filters with their contacts and audits the export (never the searched text).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportCounterpartiesHandler(OrganizationDbContext db, IAuditLogger audit, TimeProvider timeProvider) : IRequestHandler<ExportCounterpartiesQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// The most counterparties of one file.
    /// </summary>
    public const int MaxCounterparties = 10_000;

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportCounterpartiesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var counterparties = await CounterpartyDesk.Filter(db.Counterparties.AsNoTracking(), request.Search, request.Kind, request.IsActive)
            .Include(static c => c.Contacts)
            .OrderBy(static c => c.Name)
            .ThenBy(static c => c.Id)
            .Take(MaxCounterparties + 1)
            .ToListAsync(cancellationToken);
        if (counterparties.Count > MaxCounterparties)
        {
            return Error.Validation(Texts.T("Знайдено понад {0} контрагентів. Звузьте відбір, щоб експортувати їх частинами.", MaxCounterparties), "export_too_large");
        }

        var content = CounterpartySheet.Write(RegisterFormat.Csv, counterparties.SelectMany(RowsOf));
        audit.Add(AuditActions.CounterpartiesExported, details: string.Create(CultureInfo.InvariantCulture, $"Експортовано контрагентів: {counterparties.Count}"));
        await db.SaveChangesAsync(cancellationToken);
        var name = string.Create(CultureInfo.InvariantCulture, $"counterparties-{TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone):yyyyMMdd-HHmm}.csv");
        return new DownloadableFile(new MemoryStream(content), name, "text/csv");
    }

    /// <summary>
    /// The rows of a counterparty: one for each contact, or one without any.
    /// </summary>
    /// <param name="counterparty">The counterparty.</param>
    /// <returns>The rows.</returns>
    private static IEnumerable<CounterpartySheetRow> RowsOf(Counterparty counterparty)
    {
        var row = new CounterpartySheetRow(
            0,
            CounterpartySheet.NameOf(counterparty.Kind),
            counterparty.Name,
            counterparty.ShortName,
            counterparty.Edrpou ?? counterparty.TaxNumber,
            counterparty.Address,
            null,
            null,
            null,
            null);
        return counterparty.Contacts.Count == 0
            ? [row]
            : counterparty.Contacts.OrderBy(static c => c.Order).Select(c => row with { ContactName = c.FullName, Position = c.JobTitle, Email = c.Email, Phone = c.Phone });
    }
}

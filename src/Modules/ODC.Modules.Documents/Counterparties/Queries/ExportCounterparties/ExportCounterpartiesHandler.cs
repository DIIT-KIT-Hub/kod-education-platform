using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;

/// <summary>
/// Writes the counterparties of the filters with their contacts and audits the export (never the searched text).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="exports">Reads the list part by part and makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportCounterpartiesHandler(OrganizationDbContext db, ReportExports exports, IAuditLogger audit)
    : IRequestHandler<ExportCounterpartiesQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportCounterpartiesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var counterparties = 0;
        return await exports.MakeAsync(
            db,
            request.Format,
            "counterparties",
            async (rows, token) =>
            {
                counterparties = 0;
                var keys = CounterpartyDesk.Filter(db.Counterparties.AsNoTracking(), request.Search, request.Kind, request.IsActive)
                    .OrderBy(static c => c.Name)
                    .ThenBy(static c => c.Id)
                    .Select(static c => c.Id);
                var tooLong = await exports.ReadInPartsAsync(
                    keys,
                    request.Format,
                    async (part, stop) =>
                    {
                        counterparties += part.Length;
                        await AddAsync(part, rows, stop);
                    },
                    token);
                return tooLong is not null ? tooLong : CounterpartyTable.Of(Texts.T("Контрагенти"), rows, FactsOf(request));
            },
            _ => audit.Add(AuditActions.CounterpartiesExported, details: string.Create(CultureInfo.InvariantCulture, $"Експортовано контрагентів: {counterparties}")),
            cancellationToken);
    }

    /// <summary>
    /// The filters in words.
    /// </summary>
    /// <param name="request">The filters.</param>
    /// <returns>The facts.</returns>
    private static IReadOnlyList<ReportFact> FactsOf(ExportCounterpartiesQuery request) => new ReportFactList()
        .Add(Texts.T("Вид контрагента"), request.Kind is { } kind ? NameOf(kind) : null)
        .Add(Texts.T("Стан"), request.IsActive is { } active ? NameOf(active) : null)
        .AddSearch(request.Search)
        .Items;

    /// <summary>
    /// The name of a kind in the language of the interface (a row keeps the word of the import).
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    private static string NameOf(CounterpartyKind kind) => kind switch
    {
        CounterpartyKind.LegalEntity => Texts.T("Юридична особа"),
        CounterpartyKind.Entrepreneur => Texts.T("Фізична особа-підприємець"),
        _ => Texts.T("Фізична особа"),
    };

    /// <summary>
    /// The name of the filter by the state.
    /// </summary>
    /// <param name="isActive">Whether the active ones are taken.</param>
    /// <returns>The name.</returns>
    private static string NameOf(bool isActive) => isActive ? Texts.In("counterparty-state", "Активні") : Texts.In("counterparty-state", "Неактивні");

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

    /// <summary>
    /// Adds the rows of some counterparties in their order.
    /// </summary>
    /// <param name="ids">The counterparties.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AddAsync(Guid[] ids, ReportRows rows, CancellationToken cancellationToken)
    {
        var found = await db.Counterparties.AsNoTracking()
            .Include(static c => c.Contacts)
            .Where(c => ids.Contains(c.Id))
            .ToDictionaryAsync(static c => c.Id, cancellationToken);
        foreach (var row in ids.SelectMany(id => RowsOf(found[id])))
        {
            rows.Add(CounterpartyTable.RowOf(row));
        }
    }
}

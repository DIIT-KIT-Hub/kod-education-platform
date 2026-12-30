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
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportCounterpartiesHandler(OrganizationDbContext db, ReportLimits limits, IReportWriter writer, IAuditLogger audit)
    : IRequestHandler<ExportCounterpartiesQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportCounterpartiesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Everything is read first, at one moment; the file is written after the read ended. One counterparty more than the
        // file takes tells that there are too many, without counting them all.
        var max = limits.RowsOf(request.Format);
        var counterparties = await ModelRules.InSnapshotAsync(
            db,
            token => CounterpartyDesk.Filter(db.Counterparties.AsNoTracking(), request.Search, request.Kind, request.IsActive)
                .Include(static c => c.Contacts)
                .OrderBy(static c => c.Name)
                .ThenBy(static c => c.Id)
                .Take(max + 1)
                .ToListAsync(token),
            cancellationToken);
        var rows = counterparties.SelectMany(RowsOf).Take(max + 1).ToList();
        if (rows.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
        }

        var facts = new ReportFactList()
            .Add(Texts.T("Вид контрагента"), request.Kind is { } kind ? NameOf(kind) : null)
            .Add(Texts.T("Стан"), request.IsActive is { } active ? NameOf(active) : null)
            .AddSearch(request.Search)
            .Items;
        var file = await writer.WriteAsync(CounterpartyTable.Of(Texts.T("Контрагенти"), rows, facts), request.Format, "counterparties", cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        audit.Add(AuditActions.CounterpartiesExported, details: string.Create(CultureInfo.InvariantCulture, $"Експортовано контрагентів: {counterparties.Count}"));
        await db.SaveChangesAsync(cancellationToken);
        return file;
    }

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
}

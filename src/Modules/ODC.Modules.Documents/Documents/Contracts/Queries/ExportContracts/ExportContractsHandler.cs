using System.Globalization;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;

/// <summary>
/// Builds the file of the contracts the register shows the user and audits the export with its filters (never the searched
/// text).
/// </summary>
/// <param name="db">The organization's database (the audit entry).</param>
/// <param name="register">The filters, the sorting and the rows.</param>
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportContractsHandler(OrganizationDbContext db, ContractRegister register, ReportLimits limits, IReportWriter writer, IAuditLogger audit)
    : IRequestHandler<ExportContractsQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportContractsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Everything is read first, at one moment; the file is written after the read ended.
        var max = limits.RowsOf(request.Format);
        var table = await ModelRules.InSnapshotAsync(db, token => ReadAsync(request.Filter, max, token), cancellationToken);
        if (!table.IsSuccess)
        {
            return table.Error;
        }

        var file = await writer.WriteAsync(table.Value, request.Format, "contracts", cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        audit.Add(AuditActions.ContractsExported, details: Describe(request, table.Value.Rows.Count));
        await db.SaveChangesAsync(cancellationToken);
        return file;
    }

    /// <summary>
    /// What the audit entry says of an export: how many contracts, the format and the filters; that a text was searched for,
    /// never the text.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="count">How many contracts the file holds.</param>
    /// <returns>The details.</returns>
    private static string Describe(ExportContractsQuery request, int count)
    {
        var filter = request.Filter;
        List<string> parts = [string.Create(CultureInfo.InvariantCulture, $"Експортовано договорів: {count} ({request.Format})")];
        Add("стан", filter.State);
        Add("розбіжності", filter.Disagreements);
        Add("контрагент", filter.CounterpartyId);
        Add("відповідальна особа", filter.ResponsibleId);
        Add("підрозділ", filter.UnitId);
        Add("закінчуються протягом днів", filter.EndsWithin);
        Add("сума від", filter.AmountFrom?.ToString(CultureInfo.InvariantCulture));
        Add("сума до", filter.AmountTo?.ToString(CultureInfo.InvariantCulture));
        Add("валюта", filter.Currency);
        Add("пошук", filter.Search is null ? null : "так");
        return string.Join("; ", parts);

        void Add(string name, object? value)
        {
            if (value is not null)
            {
                parts.Add($"{name}: {value}");
            }
        }
    }

    /// <summary>
    /// Whether an amount includes VAT, in words.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="includesVat">Whether it does.</param>
    /// <returns>The words; none without an amount.</returns>
    private static string? VatOf(decimal? amount, bool includesVat)
    {
        if (amount is null)
        {
            return null;
        }

        return includesVat ? Texts.T("з ПДВ") : Texts.T("без ПДВ");
    }

    /// <summary>
    /// The name of a state in the language of the interface.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The name.</returns>
    private static string NameOf(ContractState state) => state switch
    {
        ContractState.Draft => Texts.In("contract-state", "Проєкт"),
        ContractState.Active => Texts.In("contract-state", "Діє"),
        ContractState.Expiring => Texts.In("contract-state", "Спливає"),
        ContractState.Expired => Texts.In("contract-state", "Строк минув"),
        ContractState.Terminated => Texts.In("contract-state", "Розірвано"),
        ContractState.Annulled => Texts.In("contract-state", "Анульовано"),
        _ => Texts.In("contract-state", "Виконано"),
    };

    /// <summary>
    /// The name of the state of the disagreements in the language of the interface.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The name; an empty cell without disagreements.</returns>
    private static string? NameOf(ContractDisagreementState state) => state switch
    {
        ContractDisagreementState.Raised => Texts.In("contract-disagreements", "Не врегульовано"),
        ContractDisagreementState.Settled => Texts.In("contract-disagreements", "Врегульовано"),
        _ => null,
    };

    /// <summary>
    /// The range of amounts in words.
    /// </summary>
    /// <param name="from">The least amount.</param>
    /// <param name="to">The largest one.</param>
    /// <returns>The words, or <see langword="null"/> without a filter.</returns>
    private static string? RangeOf(decimal? from, decimal? to) => (from, to) switch
    {
        ({ } least, { } largest) => Texts.T("від {0} до {1}", Amount(least), Amount(largest)),
        ({ } least, null) => Texts.T("від {0}", Amount(least)),
        (null, { } largest) => Texts.T("до {0}", Amount(largest)),
        _ => null,
    };

    /// <summary>
    /// Writes an amount.
    /// </summary>
    /// <param name="value">The amount.</param>
    /// <returns>The text.</returns>
    private static string Amount(decimal value) => value.ToString("#,0.00", CultureInfo.CurrentCulture);

    /// <summary>
    /// Reads the contracts of the file.
    /// </summary>
    /// <param name="filter">The filters and the sorting.</param>
    /// <param name="max">The most rows of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(ListContractsQuery filter, int max, CancellationToken cancellationToken)
    {
        var found = await register.FindAsync(filter, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        // One row more than the file takes tells that there are too many, without counting them all.
        var contracts = await register.ReadRowsAsync(register.Sort(found.Value, filter).Take(max + 1), cancellationToken);
        if (contracts.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
        }

        ReportColumn[] columns =
        [
            new(Texts.T("Реєстраційний номер"), ReportColumnKind.Code),
            new(Texts.T("Назва"), Weight: 1.5, IsDetail: true),
            new(Texts.T("Номер договору"), ReportColumnKind.Code),
            new(Texts.T("Дата договору"), ReportColumnKind.Day),
            new(Texts.T("Предмет договору"), Weight: 1.5),
            new(Texts.T("Контрагенти"), Weight: 1.5),
            new(Texts.T("Сума"), ReportColumnKind.Money),
            new(Texts.T("Валюта")),
            new(Texts.T("ПДВ"), IsDetail: true),
            new(Texts.T("Діє з"), ReportColumnKind.Day, IsDetail: true),
            new(Texts.T("Діє до"), ReportColumnKind.Day),
            new(Texts.T("Продовження"), IsDetail: true),
            new(Texts.T("Повідомити про непродовження до"), ReportColumnKind.Day, IsDetail: true),
            new(Texts.T("Статус")),
            new(Texts.T("Розбіжності")),
            new(Texts.T("Відповідальна особа")),
            new(Texts.T("Підрозділ"), IsDetail: true),
        ];
        List<IReadOnlyList<object?>> rows = [];
        foreach (var contract in contracts)
        {
            rows.Add([
                contract.RegistrationNumber,
                contract.Title,
                contract.Number,
                contract.SignedOn,
                contract.Subject,
                string.Join("; ", contract.Counterparties),
                contract.Amount,
                contract.Currency,
                VatOf(contract.Amount, contract.IncludesVat),
                contract.StartsOn,
                contract.EndsOn,
                contract.Prolongation == ContractProlongation.Automatic ? Texts.T("Автоматично") : Texts.T("Без продовження"),
                contract.NoticeOn,
                NameOf(contract.State),
                NameOf(contract.Disagreements),
                contract.Responsible?.FullName,
                contract.Unit,
            ]);
        }

        var names = new FilterNames(db, rows.Count > 0);
        var facts = new ReportFactList()
            .Add(Texts.T("Статус"), filter.State is { } state ? NameOf(state) : null)
            .Add(Texts.T("Розбіжності"), filter.Disagreements is { } disagreements ? NameOf(disagreements) ?? Texts.T("Немає") : null)
            .Add(Texts.T("Контрагент"), await names.OfCounterpartyAsync(filter.CounterpartyId, cancellationToken))
            .Add(Texts.T("Відповідальна особа"), await names.OfPersonAsync(filter.ResponsibleId, cancellationToken))
            .Add(Texts.T("Підрозділ"), await names.OfUnitAsync(filter.UnitId, cancellationToken))
            .Add(Texts.T("Закінчуються протягом днів"), filter.EndsWithin?.ToString(CultureInfo.CurrentCulture))
            .Add(Texts.T("Сума"), RangeOf(filter.AmountFrom, filter.AmountTo))
            .Add(Texts.T("Валюта"), filter.Currency)
            .AddSearch(filter.Search)
            .Items;
        var note = contracts.Exists(static c => c.EndsOn is null) ? Texts.T("Договір без дати в колонці «Діє до» безстроковий.") : null;
        return new ReportTable(Texts.T("Договори"), columns, rows, facts, note);
    }
}

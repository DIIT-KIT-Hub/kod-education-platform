using System.Globalization;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;

/// <summary>
/// Builds the file of the contracts the register shows the user and audits the export with its filters (never the searched
/// text).
/// </summary>
/// <param name="db">The organization's database (the audit entry).</param>
/// <param name="register">The filters, the sorting and the rows.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportContractsHandler(OrganizationDbContext db, ContractRegister register, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<ExportContractsQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportContractsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await register.FindAsync(request.Filter, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        // One row more than the file takes tells that there are too many, without counting them all.
        var contracts = await register.ReadRowsAsync(ContractRegister.Sort(found.Value, request.Filter).Take(ExportDocumentsHandler.MaxRows + 1), cancellationToken);
        if (contracts.Count > ExportDocumentsHandler.MaxRows)
        {
            return Error.Validation(
                Texts.T("Знайдено понад {0} документів. Звузьте відбір, щоб експортувати їх частинами.", ExportDocumentsHandler.MaxRows),
                ExportDocumentsHandler.TooLargeErrorCode);
        }

        string[] headers =
        [
            Texts.T("Реєстраційний номер"),
            Texts.T("Назва"),
            Texts.T("Номер договору"),
            Texts.T("Дата договору"),
            Texts.T("Предмет договору"),
            Texts.T("Контрагенти"),
            Texts.T("Сума"),
            Texts.T("Валюта"),
            Texts.T("ПДВ"),
            Texts.T("Діє з"),
            Texts.T("Діє до"),
            Texts.T("Продовження"),
            Texts.T("Повідомити про непродовження до"),
            Texts.T("Статус"),
            Texts.T("Розбіжності"),
            Texts.T("Відповідальна особа"),
            Texts.T("Підрозділ"),
        ];
        var rows = contracts.Select(IReadOnlyList<string?> (c) =>
        [
            c.RegistrationNumber,
            c.Title,
            c.Number,
            Day(c.SignedOn),
            c.Subject,
            string.Join("; ", c.Counterparties),
            c.Amount?.ToString("0.00", CultureInfo.CurrentCulture),
            c.Currency,
            VatOf(c.Amount, c.IncludesVat),
            Day(c.StartsOn),
            c.EndsOn is null ? Texts.T("Безстроково") : Day(c.EndsOn),
            c.Prolongation == ContractProlongation.Automatic ? Texts.T("Автоматично") : Texts.T("Без продовження"),
            Day(c.NoticeOn),
            NameOf(c.State),
            NameOf(c.Disagreements),
            c.Responsible?.FullName,
            c.Unit,
        ]);
        var content = RegisterSheet.Write(request.Format, Texts.T("Договори"), headers, rows);

        audit.Add(AuditActions.ContractsExported, details: Describe(request, contracts.Count));
        await db.SaveChangesAsync(cancellationToken);

        var name = string.Create(CultureInfo.InvariantCulture, $"contracts-{TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone):yyyyMMdd-HHmm}");
        return request.Format == RegisterFormat.Csv
            ? new DownloadableFile(new MemoryStream(content), $"{name}.csv", "text/csv")
            : new DownloadableFile(new MemoryStream(content), $"{name}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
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
    /// A day as people write it.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? Day(DateOnly? day) => day?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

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
}

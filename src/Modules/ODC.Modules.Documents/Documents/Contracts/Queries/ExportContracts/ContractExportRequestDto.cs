using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Modules.Documents.Documents.Register.Dtos;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;

/// <summary>
/// Body of <c>POST /api/v1/contracts/exports</c>: the file format with the filters and the sorting of the register.
/// </summary>
/// <param name="Format">The file format.</param>
/// <param name="State">The state filter.</param>
/// <param name="CounterpartyId">The counterparty.</param>
/// <param name="ResponsibleId">The responsible person.</param>
/// <param name="UnitId">The responsible unit (with the units under it).</param>
/// <param name="EndsWithin">Within how many days the contracts end.</param>
/// <param name="AmountFrom">The least amount.</param>
/// <param name="AmountTo">The largest amount.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Search">A part of the subject, a number or the title.</param>
/// <param name="SortBy">The sort key of the register.</param>
/// <param name="Descending">Whether the sorting is descending.</param>
/// <param name="Disagreements">The filter by the disagreements of the parties.</param>
public sealed record ContractExportRequestDto(
    [Display(Name = "Формат файлу")][Required] RegisterFormat? Format,
    ContractState? State = null,
    Guid? CounterpartyId = null,
    Guid? ResponsibleId = null,
    Guid? UnitId = null,
    int? EndsWithin = null,
    decimal? AmountFrom = null,
    decimal? AmountTo = null,
    [Display(Name = "Валюта")][MaxLength(ContractTerms.CurrencyLength)] string? Currency = null,
    [Display(Name = "Пошук")][MaxLength(256)] string? Search = null,
    [Display(Name = "Сортування")][MaxLength(32)] string? SortBy = null,
    bool? Descending = null,
    ContractDisagreementState? Disagreements = null)
{
    /// <summary>
    /// The filters and the sorting as the register takes them.
    /// </summary>
    /// <returns>The request of the register.</returns>
    public ListContractsQuery ToFilter() => new()
    {
        State = State,
        Disagreements = Disagreements,
        CounterpartyId = CounterpartyId,
        ResponsibleId = ResponsibleId,
        UnitId = UnitId,
        EndsWithin = EndsWithin,
        AmountFrom = AmountFrom,
        AmountTo = AmountTo,
        Currency = Currency,
        Search = Search,
        SortBy = SortBy,
        Descending = Descending,
    };
}

using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;

/// <summary>
/// Paging, sorting (<c>end</c>, <c>amount</c>, <c>date</c>, <c>contract</c>, <c>counterparties</c>, <c>responsible</c>,
/// <c>state</c>) and filters of the register of contracts. Not for guests.
/// </summary>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListContractsQuery : PageRequest, IQuery<Result<PagedResult<ContractListItemDto>>>
{
    /// <summary>
    /// Gets the state filter.
    /// </summary>
    public ContractState? State { get; init; }

    /// <summary>
    /// Gets the filter by the disagreements of the parties.
    /// </summary>
    public ContractDisagreementState? Disagreements { get; init; }

    /// <summary>
    /// Gets the counterparty filter.
    /// </summary>
    public Guid? CounterpartyId { get; init; }

    /// <summary>
    /// Gets the filter by the responsible person.
    /// </summary>
    public Guid? ResponsibleId { get; init; }

    /// <summary>
    /// Gets the filter by the responsible unit, with the units under it.
    /// </summary>
    public Guid? UnitId { get; init; }

    /// <summary>
    /// Gets within how many days, today included, the contracts in force end.
    /// </summary>
    public int? EndsWithin { get; init; }

    /// <summary>
    /// Gets the least amount.
    /// </summary>
    public decimal? AmountFrom { get; init; }

    /// <summary>
    /// Gets the largest amount.
    /// </summary>
    public decimal? AmountTo { get; init; }

    /// <summary>
    /// Gets the currency filter.
    /// </summary>
    [Display(Name = "Валюта")]
    [MaxLength(ContractTerms.CurrencyLength)]
    public string? Currency { get; init => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant(); }
}

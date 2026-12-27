using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterparties;

/// <summary>
/// The directory of counterparties by name, narrowed by a part of a name or of the public code, the kind and the state. Sorted
/// by <c>name</c>, <c>kind</c>, <c>contacts</c> or, for whoever keeps the directory, <c>code</c>.
/// </summary>
[RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage)]
public sealed record ListCounterpartiesQuery : PageRequest, IQuery<PagedResult<CounterpartyListItemDto>>
{
    /// <summary>
    /// Gets the kind filter.
    /// </summary>
    public CounterpartyKind? Kind { get; init; }

    /// <summary>
    /// Gets the state filter: the active ones, the inactive ones, or all when not given.
    /// </summary>
    public bool? IsActive { get; init; }
}

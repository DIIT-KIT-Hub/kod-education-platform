using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;

/// <summary>
/// The active counterparties an author picks from.
/// </summary>
/// <param name="Search">A part of a name or of the public code.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage)]
public sealed record ListCounterpartyOptionsQuery(string? Search) : IQuery<IReadOnlyList<CounterpartyOptionDto>>;

using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;

/// <summary>
/// The active counterparties an author, a registrar or whoever keeps the deals picks from.
/// </summary>
/// <param name="Search">A part of a name or of the public code.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage, Permissions.Documents.Register, Permissions.Deals.Manage)]
public sealed record ListCounterpartyOptionsQuery(string? Search) : IQuery<IReadOnlyList<CounterpartyOptionDto>>;

using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;

/// <summary>
/// The active counterparties an author or a registrar picks from.
/// </summary>
/// <param name="Search">A part of a name or of the public code.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage, Permissions.Documents.Register)]
public sealed record ListCounterpartyOptionsQuery(string? Search) : IQuery<IReadOnlyList<CounterpartyOptionDto>>;

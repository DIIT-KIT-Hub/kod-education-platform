using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyContacts;

/// <summary>
/// The contacts of active counterparties that have an e-mail address.
/// </summary>
/// <param name="Search">A part of a name, of an address or of the public code.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage)]
public sealed record ListCounterpartyContactsQuery(string? Search) : IQuery<IReadOnlyList<CounterpartyContactOptionDto>>;

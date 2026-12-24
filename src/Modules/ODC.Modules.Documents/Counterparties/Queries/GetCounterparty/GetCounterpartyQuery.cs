using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;

/// <summary>
/// A counterparty with its contacts.
/// </summary>
/// <param name="Id">The counterparty.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage)]
public sealed record GetCounterpartyQuery(Guid Id) : IQuery<Result<CounterpartyDetailsDto>>;

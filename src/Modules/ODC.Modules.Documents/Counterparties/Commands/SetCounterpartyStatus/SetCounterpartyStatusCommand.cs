using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;

/// <summary>
/// Offers a counterparty to the authors, or stops offering it; the documents that name it keep it.
/// </summary>
/// <param name="Id">The counterparty.</param>
/// <param name="IsActive">Whether it is offered.</param>
[RequirePermission(Permissions.Counterparties.Manage)]
public sealed record SetCounterpartyStatusCommand(Guid Id, bool IsActive) : ICommand<Result>;

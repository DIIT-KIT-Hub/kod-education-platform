using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Commands.DeleteCounterparty;

/// <summary>
/// Deletes a counterparty no document names.
/// </summary>
/// <param name="Id">The counterparty.</param>
[RequirePermission(Permissions.Counterparties.Manage)]
public sealed record DeleteCounterpartyCommand(Guid Id) : ICommand<Result>;

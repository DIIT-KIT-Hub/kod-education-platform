using ODC.Modules.Documents.Counterparties.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;

/// <summary>
/// Adds a counterparty to the directory of the organization.
/// </summary>
/// <param name="Data">The counterparty.</param>
[RequirePermission(Permissions.Counterparties.Manage)]
public sealed record CreateCounterpartyCommand(CounterpartyData Data) : ICommand<Result<Guid>>;

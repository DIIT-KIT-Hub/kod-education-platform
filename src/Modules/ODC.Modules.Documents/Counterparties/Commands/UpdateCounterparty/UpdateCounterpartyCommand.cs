using ODC.Modules.Documents.Counterparties.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Commands.UpdateCounterparty;

/// <summary>
/// Changes a counterparty whole, its contacts too.
/// </summary>
/// <param name="Id">The counterparty.</param>
/// <param name="Data">What it becomes.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Counterparties.Manage)]
public sealed record UpdateCounterpartyCommand(Guid Id, CounterpartyData Data, string? Revision = null) : ICommand<Result>;

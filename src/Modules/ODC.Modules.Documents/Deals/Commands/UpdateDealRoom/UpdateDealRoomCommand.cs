using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;

/// <summary>
/// Changes the name, the description and the counterparties of a deal room.
/// </summary>
/// <param name="Id">The room.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">What the deal is about.</param>
/// <param name="CounterpartyIds">The counterparties.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record UpdateDealRoomCommand(Guid Id, string Name, string? Description, IReadOnlyList<Guid> CounterpartyIds, string? Revision = null) : ICommand<Result>;

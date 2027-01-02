using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.CreateDealRoom;

/// <summary>
/// Creates a deal room, led by whoever creates it.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Description">What the deal is about.</param>
/// <param name="OrganizationUnitId">The unit that leads the deal; <see langword="null"/> for that of the user's position.</param>
/// <param name="CounterpartyIds">The counterparties.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record CreateDealRoomCommand(string Name, string? Description, Guid? OrganizationUnitId, IReadOnlyList<Guid> CounterpartyIds) : ICommand<Result<Guid>>;

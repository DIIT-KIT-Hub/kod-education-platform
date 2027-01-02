using ODC.Modules.Documents.Deals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;

/// <summary>
/// Lets people into a deal room, those of other organizations as guests.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="UserIds">The people.</param>
/// <param name="Role">What they do in the room.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record AddDealRoomMembersCommand(Guid RoomId, IReadOnlyList<Guid> UserIds, DealRoomRole Role) : ICommand<Result>;

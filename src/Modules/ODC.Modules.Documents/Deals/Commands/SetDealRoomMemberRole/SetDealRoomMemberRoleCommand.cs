using ODC.Modules.Documents.Deals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomMemberRole;

/// <summary>
/// Makes a member of a deal room its lead, or a lead an ordinary member.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="UserId">The person.</param>
/// <param name="Role">What they do in the room.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record SetDealRoomMemberRoleCommand(Guid RoomId, Guid UserId, DealRoomRole Role) : ICommand<Result>;

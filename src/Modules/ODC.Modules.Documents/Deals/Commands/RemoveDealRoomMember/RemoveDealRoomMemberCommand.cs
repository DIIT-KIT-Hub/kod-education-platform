using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Commands.RemoveDealRoomMember;

/// <summary>
/// Takes a person out of a deal room, or lets the user leave it.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="UserId">The person.</param>
[NoPermission("the leads of the room, and every member about themselves; the handler checks it")]
public sealed record RemoveDealRoomMemberCommand(Guid RoomId, Guid UserId) : ICommand<Result>;

using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomMembers;

/// <summary>
/// The people in a deal room now.
/// </summary>
/// <param name="RoomId">The room.</param>
[NoPermission("the members of the room and whoever keeps the deals of its unit; the handler checks it")]
public sealed record ListDealRoomMembersQuery(Guid RoomId) : IQuery<Result<IReadOnlyList<DealRoomMemberDto>>>;

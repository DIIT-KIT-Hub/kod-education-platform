using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoomTimeline;

/// <summary>
/// What happened in a deal room since the user is in it.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="Page">The page (from 1).</param>
[NoPermission("the members of the room and whoever keeps the deals of its unit; the handler checks it")]
public sealed record GetDealRoomTimelineQuery(Guid RoomId, int Page = 1) : IQuery<Result<DealRoomTimelineDto>>;

using ODC.Modules.Documents.Deals.Dtos;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoomTimeline;

/// <summary>
/// A page of the timeline of a deal room.
/// </summary>
/// <param name="Events">The lines, the newest first.</param>
/// <param name="Since">The moment the user joined the room, before which they are told nothing; <see langword="null"/> for whoever keeps the deals of its unit without being in it.</param>
/// <param name="IsTruncated">Whether the oldest lines are left out; the file holds them all.</param>
public sealed record DealRoomTimelineDto(PagedResult<DealRoomTimelineItemDto> Events, DateTimeOffset? Since, bool IsTruncated);

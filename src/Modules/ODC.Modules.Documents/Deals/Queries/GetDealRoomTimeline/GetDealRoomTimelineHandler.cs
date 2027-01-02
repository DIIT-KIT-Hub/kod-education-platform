using ODC.Modules.Documents.Deals.Dtos;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoomTimeline;

/// <summary>
/// Cuts the page out of the merged lines: they come from several tables, so no query pages them.
/// </summary>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="timeline">Reads the lines.</param>
internal sealed class GetDealRoomTimelineHandler(DealRoomDesk desk, DealRoomTimeline timeline) : IRequestHandler<GetDealRoomTimelineQuery, Result<DealRoomTimelineDto>>
{
    /// <summary>
    /// How many lines a page has.
    /// </summary>
    public const int PageSize = 30;

    /// <inheritdoc />
    public async Task<Result<DealRoomTimelineDto>> HandleAsync(GetDealRoomTimelineQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (items, isTruncated) = await timeline.ReadAsync(found.Value, DealRoomTimeline.MaxShown, cancellationToken);
        var page = new PageRequest { Page = request.Page, PageSize = PageSize }.CurrentPage;
        return new DealRoomTimelineDto(
            new PagedResult<DealRoomTimelineItemDto>([.. items.Skip((page - 1) * PageSize).Take(PageSize)], page, PageSize, items.Count),
            found.Value.Place?.JoinedAt,
            isTruncated);
    }
}

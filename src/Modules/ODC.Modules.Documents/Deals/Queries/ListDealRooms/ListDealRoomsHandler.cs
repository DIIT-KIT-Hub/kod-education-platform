using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Dtos;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRooms;

/// <summary>
/// Pages the rooms.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared rules of the rooms.</param>
internal sealed class ListDealRoomsHandler(OrganizationDbContext db, ICurrentUser currentUser, DealRoomDesk desk) : IRequestHandler<ListDealRoomsQuery, PagedResult<DealRoomListItemDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<DealRoomListItemDto>> HandleAsync(ListDealRoomsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var me = currentUser.Id ?? Guid.Empty;
        var rooms = await desk.FilterVisibleAsync(db.DealRooms.AsNoTracking(), cancellationToken);
        if (request.State is { } state)
        {
            rooms = rooms.Where(r => r.State == state);
        }

        if (request.IsMine is true)
        {
            var mine = DealRoomGround.PlacesOf(db, me, desk.IsGuest).Select(static m => m.RoomId);
            rooms = rooms.Where(r => mine.Contains(r.Id));
        }

        if (request.Search is { } search)
        {
            var pattern = SearchPattern.Containing(search);
            rooms = rooms.Where(r => EF.Functions.ILike(r.Name, pattern, SearchPattern.Escape));
        }

        var page = await Sort(rooms, request)
            .ThenById()
            .ToPagedResultAsync(
                rows => rows.Select(r => new DealRoomListItemDto(
                    r.Id,
                    r.Name,
                    r.State,
                    db.Set<DealRoomMember>().Where(m => m.RoomId == r.Id && m.UserId == me && m.LeftAt == null).Select(static m => (DealRoomRole?)m.Role).FirstOrDefault(),
                    db.Set<DealRoomMember>().Count(m => m.RoomId == r.Id && m.LeftAt == null),
                    r.Counterparties.OrderBy(static c => c.Counterparty!.Name).Select(static c => c.Counterparty!.ShortName ?? c.Counterparty.Name).ToList(),
                    r.CreatedAt,
                    db.Set<DealRoomEvent>().Where(e => e.RoomId == r.Id).Max(static e => (DateTimeOffset?)e.Moment) ?? r.CreatedAt)),
                request,
                cancellationToken);
        return desk.IsGuest ? page with { Items = [.. page.Items.Select(static r => r with { Counterparties = [] })] } : page;
    }

    /// <summary>
    /// Sorts the rooms by the asked column, by default the latest activity first.
    /// </summary>
    /// <param name="rooms">The rooms.</param>
    /// <param name="request">The sort key and the direction.</param>
    /// <returns>The sorted query.</returns>
    private IOrderedQueryable<DealRoom> Sort(IQueryable<DealRoom> rooms, ListDealRoomsQuery request) => request.SortBy switch
    {
        "name" => rooms.OrderByDirection(static r => r.Name, request.IsDescending),
        "created" => rooms.OrderByDirection(static r => r.CreatedAt, request.IsDescending),
        _ => rooms.OrderByDirection(r => db.Set<DealRoomEvent>().Where(e => e.RoomId == r.Id).Max(static e => (DateTimeOffset?)e.Moment), request.Descending ?? true),
    };
}

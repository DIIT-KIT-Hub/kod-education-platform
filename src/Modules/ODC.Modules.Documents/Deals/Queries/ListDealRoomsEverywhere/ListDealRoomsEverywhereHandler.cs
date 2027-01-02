using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomsEverywhere;

/// <summary>
/// Gathers the rooms of each organization by the rule of that organization: without a position there the person is a guest.
/// </summary>
/// <param name="across">Reads each organization of the person.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ListDealRoomsEverywhereHandler(IAcrossOrganizations across, ICurrentUser currentUser)
    : IRequestHandler<ListDealRoomsEverywhereQuery, IReadOnlyList<DealRoomPlaceDto>>
{
    /// <summary>
    /// The largest number of rooms in the list.
    /// </summary>
    private const int MaxRooms = 200;

    /// <inheritdoc />
    public async Task<IReadOnlyList<DealRoomPlaceDto>> HandleAsync(ListDealRoomsEverywhereQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return [];
        }

        var parts = await across.ReadEachAsync(me, db => ReadAsync(db, me, cancellationToken), cancellationToken);
        return parts
            .SelectMany(static p => p.Value.Select(r => r with
            {
                OrganizationId = p.Organization.Id,
                OrganizationCode = p.Organization.Code,
                OrganizationName = p.Organization.ShortName ?? p.Organization.Name,
            }))
            .OrderByDescending(static r => r.ActiveAt)
            .Take(MaxRooms)
            .ToList();
    }

    /// <summary>
    /// Reads the rooms of a person in one organization.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="me">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rooms, the latest activity first.</returns>
    private static async Task<List<DealRoomPlaceDto>> ReadAsync(OrganizationDbContext db, Guid me, CancellationToken cancellationToken)
    {
        var isGuest = !await db.StaffPositions.AsNoTracking().AnyAsync(p => p.UserId == me, cancellationToken);
        var rows = await DealRoomGround.PlacesOf(db, me, isGuest)
            .Join(
                db.Set<DealRoom>(),
                static m => m.RoomId,
                static r => r.Id,
                (m, r) => new
                {
                    r.Id,
                    r.Name,
                    r.State,
                    m.Role,
                    Members = db.Set<DealRoomMember>().Count(x => x.RoomId == r.Id && x.LeftAt == null),
                    ActiveAt = db.Set<DealRoomEvent>().Where(e => e.RoomId == r.Id).Max(static e => (DateTimeOffset?)e.Moment) ?? r.CreatedAt,
                })
            .OrderByDescending(static r => r.ActiveAt)
            .ThenBy(static r => r.Id)
            .Take(MaxRooms)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(static r => new DealRoomPlaceDto(r.Id, r.Name, r.State, r.Role, r.Members, r.ActiveAt, Guid.Empty, string.Empty, string.Empty));
    }
}

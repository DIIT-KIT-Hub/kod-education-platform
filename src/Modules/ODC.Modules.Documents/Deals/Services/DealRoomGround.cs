using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The places people hold in deal rooms now: the one rule of who is in a room, asked by every list of rooms and by the
/// visibility of their documents.
/// </summary>
internal static class DealRoomGround
{
    /// <summary>
    /// The places of a person in rooms they may open. A guest opens no room in the archive, and a person who left the
    /// organization only those a member let them into afterwards.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The person.</param>
    /// <param name="isGuest">Whether the person acts in the organization as a guest.</param>
    /// <returns>The places.</returns>
    public static IQueryable<DealRoomMember> PlacesOf(OrganizationDbContext db, Guid userId, bool isGuest)
    {
        ArgumentNullException.ThrowIfNull(db);
        var places = db.Set<DealRoomMember>().AsNoTracking().Where(m => m.UserId == userId && m.LeftAt == null);
        if (!isGuest)
        {
            return places;
        }

        var rooms = db.Set<DealRoom>();
        var people = db.Members;
        return places.Where(m => rooms.Any(r => r.Id == m.RoomId && r.State != DealRoomState.Archived)
            && !people.Any(p => p.Id == m.UserId && p.LeftAt != null && p.LeftAt >= m.JoinedAt));
    }
}

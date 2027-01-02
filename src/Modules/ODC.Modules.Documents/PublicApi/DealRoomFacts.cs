using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// The Documents module's answers about deal rooms to other modules (the notifications).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class DealRoomFacts(OrganizationDbContext db) : IDealRoomFacts
{
    /// <inheritdoc />
    public async Task<DealRoomFactsDto?> GetAsync(Guid roomId, CancellationToken cancellationToken)
    {
        var room = await db.DealRooms.AsNoTracking()
            .Where(r => r.Id == roomId)
            .Select(static r => new { r.Name, r.State })
            .FirstOrDefaultAsync(cancellationToken);
        if (room is null)
        {
            return null;
        }

        var people = await db.DealRoomMembers.AsNoTracking()
            .Where(m => m.RoomId == roomId && m.LeftAt == null && m.User!.IsActive)
            .Select(static m => new { m.UserId, m.Role, m.JoinedAt, WorksHere = m.User!.Positions.Any(), DepartedAt = m.User.LeftAt })
            .ToListAsync(cancellationToken);

        // A guest opens no archived room, nor one they were in before they left the organization (DealRoomGround.PlacesOf).
        var present = people
            .Where(p => p.WorksHere || (room.State != DealRoomState.Archived && (p.DepartedAt is null || p.DepartedAt < p.JoinedAt)))
            .ToList();
        return new DealRoomFactsDto(
            room.Name,
            [.. present.Select(static p => p.UserId)],
            [.. present.Where(static p => p.Role == DealRoomRole.Lead).Select(static p => p.UserId)],
            await db.DealRoomOffers.AsNoTracking().AnyAsync(o => o.RoomId == roomId && o.State == DealOfferState.Pending, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<bool> ShowsAsync(Guid roomId, Guid documentId, CancellationToken cancellationToken)
    {
        var place = await db.DealRoomDocuments.AsNoTracking()
            .Where(d => d.RoomId == roomId && d.DocumentId == documentId)
            .Select(static d => new { d.ShowsDraft })
            .FirstOrDefaultAsync(cancellationToken);
        return place is not null
            && (place.ShowsDraft || await DealRoomGround.LeftDraft(db.Documents.AsNoTracking()).AnyAsync(d => d.Id == documentId, cancellationToken));
    }
}

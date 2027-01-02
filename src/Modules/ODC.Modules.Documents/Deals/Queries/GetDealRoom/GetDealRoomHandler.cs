using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoom;

/// <summary>
/// Reads the room for the user and marks their notifications about it read.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="domainEvents">Tells that the user saw the room.</param>
internal sealed class GetDealRoomHandler(OrganizationDbContext db, DealRoomDesk desk, DomainEvents domainEvents) : IRequestHandler<GetDealRoomQuery, Result<DealRoomDto>>
{
    /// <inheritdoc />
    public async Task<Result<DealRoomDto>> HandleAsync(GetDealRoomQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (room, place, mayLead) = (found.Value.Room, found.Value.Place, found.Value.MayLead);
        domainEvents.Raise(new ItemSeen(found.Value.UserId, room.Id));
        var unit = await db.OrganizationUnits.AsNoTracking().Where(u => u.Id == room.OrganizationUnitId).Select(static u => u.Name).FirstAsync(cancellationToken);
        var creator = await db.Members.AsNoTracking()
            .Where(m => m.Id == room.CreatedById)
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .FirstAsync(cancellationToken);
        return new DealRoomDto(
            room.Id,
            room.Name,
            room.Description,
            room.State,
            unit,
            creator,
            room.CreatedAt,
            room.ClosedAt,
            desk.IsGuest ? [] : await ReadCounterpartiesAsync([.. room.Counterparties.Select(static c => c.CounterpartyId)], cancellationToken),
            place is null ? null : room.ChatId,
            place?.Role,
            place?.JoinedAt,
            mayLead,
            desk.IsGuest,
            mayLead ? Revisions.Of(db, room) : null);
    }

    /// <summary>
    /// Reads the names of counterparties.
    /// </summary>
    /// <param name="ids">The counterparties.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counterparties by name.</returns>
    private async Task<List<DealRoomCounterpartyDto>> ReadCounterpartiesAsync(List<Guid> ids, CancellationToken cancellationToken)
        => await db.Counterparties.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .OrderBy(static c => c.Name)
            .Select(static c => new DealRoomCounterpartyDto(c.Id, c.Name))
            .ToListAsync(cancellationToken);
}

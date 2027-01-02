using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.EventHandlers;

/// <summary>
/// Ends the time of a person who left the organization in its deal rooms and their chats. Like the chats of their own, a
/// departure delivered late undoes nothing that happened since: whoever holds a position here again stays, and only the rooms
/// joined up to the departure go. The last lead goes too; whoever keeps the deals of the unit may then name another.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="chats">The chats of the rooms.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DealRoomOffboarding(OrganizationDbContext db, DealRoomDesk desk, IRoomChats chats, IAuditLogger audit, TimeProvider timeProvider)
    : IDomainEventHandler<LeftOrganization>
{
    /// <inheritdoc />
    public async Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var person = domainEvent.UserId;
        if (await db.StaffPositions.AsNoTracking().AnyAsync(p => p.UserId == person, cancellationToken))
        {
            return;
        }

        var departure = await db.Members.AsNoTracking().Where(m => m.Id == person).Select(static m => m.LeftAt).FirstOrDefaultAsync(cancellationToken)
            ?? timeProvider.GetUtcNow();
        var rooms = await db.DealRoomMembers.AsNoTracking()
            .Where(m => m.UserId == person && m.LeftAt == null && m.JoinedAt <= departure)
            .Select(static m => m.RoomId)
            .ToListAsync(cancellationToken);
        foreach (var roomId in rooms)
        {
            await LeaveAsync(roomId, person, departure, cancellationToken);
        }
    }

    /// <summary>
    /// Takes the person out of one room.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="person">The person.</param>
    /// <param name="departure">When they left the organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The change was refused: the outbox delivers the event again.</exception>
    private async Task LeaveAsync(Guid roomId, Guid person, DateTimeOffset departure, CancellationToken cancellationToken)
    {
        Guid? left = null;
        var result = await desk.ChangeAsync(
            DealRoomDesk.MembersLock,
            roomId,
            async ct =>
            {
                left = null;
                var member = await db.DealRoomMembers.FirstOrDefaultAsync(m => m.RoomId == roomId && m.UserId == person && m.LeftAt == null && m.JoinedAt <= departure, ct);
                if (member is null)
                {
                    return Result.Success();
                }

                var room = await db.DealRooms.FirstAsync(r => r.Id == roomId, ct);
                member.Leave(timeProvider.GetUtcNow());
                desk.Record(roomId, DealRoomEventKind.MemberLeft, person, personId: person);
                await chats.RemoveMembersAsync(room.ChatId, person, [person], ct);
                audit.Add(AuditActions.DealRoomMemberRemoved, nameof(DealRoom), roomId.ToString(), $"«{room.Name}»");
                await db.SaveChangesAsync(ct);
                left = room.ChatId;
                return Result.Success();
            },
            cancellationToken);
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"Deal room {roomId} refused to let a person who left the organization go: {result.Error.Code}.");
        }

        if (left is { } chat)
        {
            await chats.AnnounceAsync(chat, [], [person], cancellationToken);
        }
    }
}

using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.RemoveDealRoomMember;

/// <summary>
/// Ends the person's time in the room and its chat; also in a closed room, since this only takes access away. What their
/// notifications say of the room goes with it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="people">The people of the rooms.</param>
/// <param name="chats">The chats of the rooms.</param>
/// <param name="domainEvents">Tells whose notifications lose their text.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RemoveDealRoomMemberHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    DealRoomPeople people,
    IRoomChats chats,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<RemoveDealRoomMemberCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveDealRoomMemberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = Guid.Empty;
        var result = await desk.ChangeAsync(
            DealRoomDesk.MembersLock,
            request.RoomId,
            async ct =>
            {
                var found = await desk.FindAsync(request.RoomId, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var (room, me) = (found.Value.Room, found.Value.UserId);
                var leaves = request.UserId == me;
                if (!leaves && !found.Value.MayLead)
                {
                    return DealRoomDesk.CannotLead();
                }

                var member = await db.DealRoomMembers.FirstOrDefaultAsync(m => m.RoomId == room.Id && m.UserId == request.UserId && m.LeftAt == null, ct);
                if (member is null)
                {
                    return DealRoomPeople.NotFound();
                }

                if (member.Role == DealRoomRole.Lead && await people.IsLastLeadAsync(room.Id, member.UserId, ct))
                {
                    return DealRoomPeople.LastLead();
                }

                member.Leave(timeProvider.GetUtcNow());
                desk.Record(room.Id, leaves ? DealRoomEventKind.MemberLeft : DealRoomEventKind.MemberRemoved, me, personId: member.UserId);
                await chats.RemoveMembersAsync(room.ChatId, me, [member.UserId], ct);
                domainEvents.Raise(new ItemWithheld(room.Id, [member.UserId]));
                audit.Add(AuditActions.DealRoomMemberRemoved, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»");
                await db.SaveChangesAsync(ct);
                chatId = room.ChatId;
                return Result.Success();
            },
            cancellationToken);
        if (result.IsSuccess)
        {
            await chats.AnnounceAsync(chatId, [], [request.UserId], cancellationToken);
        }

        return result;
    }
}

using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;

/// <summary>
/// Lets the people in: their rows, their admission to the organization and their places in the chat stand or fall together.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="people">The people of the rooms.</param>
/// <param name="chats">The chats of the rooms.</param>
/// <param name="domainEvents">Tells the people.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AddDealRoomMembersHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    DealRoomPeople people,
    IRoomChats chats,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<AddDealRoomMembersCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(AddDealRoomMembersCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ids = request.UserIds.Distinct().ToList();
        var chatId = Guid.Empty;
        var result = await desk.ChangeAsync(
            DealRoomDesk.MembersLock,
            request.RoomId,
            async ct =>
            {
                var found = await desk.FindToLeadAsync(request.RoomId, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var (room, me) = (found.Value.Room, found.Value.UserId);
                if (room.State != DealRoomState.Open)
                {
                    return DealRoomDesk.Closed();
                }

                var known = await db.DealRoomMembers.Where(m => m.RoomId == room.Id).ToListAsync(ct);
                if (known.Exists(m => m.LeftAt is null && ids.Contains(m.UserId)))
                {
                    return Error.Conflict(Texts.T("Хтось із цих людей уже є серед учасників угоди."), "deal_room_member_taken");
                }

                if (known.Count(static m => m.LeftAt is null) + ids.Count > DealRoom.MaxMembers)
                {
                    return Error.Validation(Texts.T("Угода може мати не більше {0} учасників.", DealRoom.MaxMembers), "deal_room_member_limit");
                }

                if (await people.CheckAsync(ids, request.Role, ct) is { } refusal)
                {
                    return refusal;
                }

                var moment = timeProvider.GetUtcNow();
                await people.AdmitAsync(ids, ct);
                foreach (var id in ids)
                {
                    if (known.Find(m => m.UserId == id) is { } former)
                    {
                        former.Return(request.Role, me, moment);
                    }
                    else
                    {
                        db.DealRoomMembers.Add(new DealRoomMember(room.Id, id, request.Role, me, moment));
                    }

                    desk.Record(room.Id, DealRoomEventKind.MemberAdded, me, personId: id);
                }

                await chats.AddMembersAsync(room.ChatId, me, ids, ct);
                domainEvents.Raise(new DealRoomMemberAdded(room.Id, me, ids));
                audit.Add(AuditActions.DealRoomMemberAdded, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»: {ids.Count}");
                await db.SaveChangesAsync(ct);
                chatId = room.ChatId;
                return Result.Success();
            },
            cancellationToken);
        if (result.IsSuccess)
        {
            await chats.AnnounceAsync(chatId, ids, [], cancellationToken);
        }

        return result;
    }
}

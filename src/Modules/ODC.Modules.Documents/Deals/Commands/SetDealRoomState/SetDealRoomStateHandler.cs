using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomState;

/// <summary>
/// Moves the room with its chat: a closed one takes no messages, and the guests are out of the chat of one in the archive,
/// as they are out of the room, until it is opened again.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="people">The people of the rooms.</param>
/// <param name="chats">The chats of the rooms.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SetDealRoomStateHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    DealRoomPeople people,
    IRoomChats chats,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<SetDealRoomStateCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SetDealRoomStateCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Guid? moved = null;
        List<Guid> joined = [];
        List<Guid> removed = [];
        var result = await desk.ChangeAsync(
            DealRoomDesk.RoomsLock,
            null,
            async ct =>
            {
                moved = null;
                joined = [];
                removed = [];

                // The people stay as they are while the chat follows the room.
                await CountLimits.LockAsync(db, DealRoomDesk.MembersLock, request.Id, ct);
                var found = await desk.FindToLeadAsync(request.Id, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var (room, me) = (found.Value.Room, found.Value.UserId);
                if (Revisions.IsStale(request.Revision, Revisions.Of(db, room)))
                {
                    return Error.Concurrency();
                }

                var former = room.State;
                if (former == request.State)
                {
                    return Result.Success();
                }

                if (request.State == DealRoomState.Open && await db.DealRooms.CountAsync(static r => r.State == DealRoomState.Open, ct) >= DealRoom.MaxOpen)
                {
                    return DealRoomDesk.TooManyRooms();
                }

                room.MoveTo(request.State, timeProvider.GetUtcNow());
                await chats.SetClosedAsync(room.ChatId, request.State != DealRoomState.Open, ct);
                if (request.State == DealRoomState.Archived)
                {
                    removed = await people.GetGuestsAsync(room.Id, ct);
                    await chats.RemoveMembersAsync(room.ChatId, me, removed, ct);
                }
                else if (former == DealRoomState.Archived)
                {
                    joined = await people.GetGuestsAsync(room.Id, ct);
                    await chats.AddMembersAsync(room.ChatId, me, joined, ct);
                }

                var (kind, action) = request.State switch
                {
                    DealRoomState.Open => (DealRoomEventKind.Reopened, AuditActions.DealRoomReopened),
                    DealRoomState.Closed => (DealRoomEventKind.Closed, AuditActions.DealRoomClosed),
                    _ => (DealRoomEventKind.Archived, AuditActions.DealRoomArchived),
                };
                desk.Record(room.Id, kind, me);
                audit.Add(action, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»");
                await db.SaveChangesAsync(ct);
                moved = room.ChatId;
                return Result.Success();
            },
            cancellationToken);
        if (result.IsSuccess && moved is { } chat)
        {
            await chats.AnnounceAsync(chat, joined, removed, cancellationToken);
        }

        return result;
    }
}

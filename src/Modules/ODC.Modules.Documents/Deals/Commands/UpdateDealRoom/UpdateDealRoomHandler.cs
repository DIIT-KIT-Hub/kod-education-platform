using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;

/// <summary>
/// Changes the room, and the title of its chat with its name.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="chats">The chats of the rooms.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class UpdateDealRoomHandler(OrganizationDbContext db, DealRoomDesk desk, IRoomChats chats, IAuditLogger audit) : IRequestHandler<UpdateDealRoomCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateDealRoomCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Guid? renamed = null;
        var result = await desk.ChangeAsync(
            DealRoomDesk.MembersLock,
            request.Id,
            async ct =>
            {
                renamed = null;
                var found = await desk.FindToLeadAsync(request.Id, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var room = found.Value.Room;
                if (Revisions.IsStale(request.Revision, Revisions.Of(db, room)))
                {
                    return Error.Concurrency();
                }

                if (room.State != DealRoomState.Open)
                {
                    return DealRoomDesk.Closed();
                }

                if (await desk.CheckCounterpartiesAsync(request.CounterpartyIds, [.. room.Counterparties.Select(static c => c.CounterpartyId)], ct) is { } refusal)
                {
                    return refusal;
                }

                var former = room.Name;
                room.Describe(request.Name, request.Description);
                room.SetCounterparties(request.CounterpartyIds);
                db.ChangeTracker.DetectChanges();
                Revisions.CountParts<DealRoom, DealRoomCounterparty>(db, room, static r => r.Name);
                if (!string.Equals(former, room.Name, StringComparison.Ordinal))
                {
                    await chats.RenameAsync(room.ChatId, found.Value.UserId, room.Name, ct);
                    renamed = room.ChatId;
                }

                audit.Add(AuditActions.DealRoomUpdated, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»");
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
        if (result.IsSuccess && renamed is { } chat)
        {
            await chats.AnnounceAsync(chat, [], [], cancellationToken);
        }

        return result;
    }
}

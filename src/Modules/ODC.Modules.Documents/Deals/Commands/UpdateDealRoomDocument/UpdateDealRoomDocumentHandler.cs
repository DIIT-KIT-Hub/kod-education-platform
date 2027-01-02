using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoomDocument;

/// <summary>
/// Changes the row of the document; the whole list is numbered anew when it moves.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="papers">The rules of their documents.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class UpdateDealRoomDocumentHandler(OrganizationDbContext db, DealRoomDesk desk, DealRoomPapers papers, DocumentVisibility visibility, IAuditLogger audit)
    : IRequestHandler<UpdateDealRoomDocumentCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(UpdateDealRoomDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ChangeAsync(
            DealRoomPapers.DocumentsLock,
            request.RoomId,
            async ct =>
            {
                var found = await desk.FindToLeadAsync(request.RoomId, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var room = found.Value.Room;
                if (room.State != DealRoomState.Open)
                {
                    return DealRoomDesk.Closed();
                }

                var held = await db.DealRoomDocuments.Where(d => d.RoomId == room.Id).OrderBy(static d => d.Position).ThenBy(static d => d.DocumentId).ToListAsync(ct);
                var changed = held.Find(d => d.DocumentId == request.DocumentId);
                if (changed is null || !await (await visibility.FindAmongAsync([request.DocumentId], ct)).AnyAsync(ct))
                {
                    return DealRoomPapers.NotInRoom();
                }

                if (request.ShowsDraft is { } shows && shows != changed.ShowsDraft)
                {
                    if (!await papers.ManagesAsync(changed.DocumentId, ct))
                    {
                        return DealRoomPapers.CannotManage();
                    }

                    changed.ShowDraft(shows);
                }

                if (request.Position is { } place)
                {
                    held.Remove(changed);
                    held.Insert(Math.Clamp(place - 1, 0, held.Count), changed);
                    for (var i = 0; i < held.Count; i++)
                    {
                        held[i].Place(i + 1);
                    }
                }

                audit.Add(AuditActions.DealRoomUpdated, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»");
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
    }
}

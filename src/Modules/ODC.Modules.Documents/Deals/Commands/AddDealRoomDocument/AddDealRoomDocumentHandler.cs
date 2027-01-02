using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;

/// <summary>
/// Puts the document at the end of the room's list.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="papers">The rules of their documents.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="domainEvents">Tells the members.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AddDealRoomDocumentHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    DealRoomPapers papers,
    DocumentVisibility visibility,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<AddDealRoomDocumentCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(AddDealRoomDocumentCommand request, CancellationToken cancellationToken)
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

                var (room, me) = (found.Value.Room, found.Value.UserId);
                if (room.State != DealRoomState.Open)
                {
                    return DealRoomDesk.Closed();
                }

                // A document the user does not see does not exist for them.
                var seen = (await visibility.FindAmongAsync([request.DocumentId], ct)).IgnoreAutoIncludes();
                if (!await seen.AnyAsync(ct))
                {
                    return DocumentService.NotFound();
                }

                var number = await (await papers.FilterOfferableAsync(seen, ct)).Select(static d => new { d.RegistrationNumber }).FirstOrDefaultAsync(ct);
                if (number is null)
                {
                    return DealRoomPapers.Unavailable();
                }

                var held = await db.DealRoomDocuments.Where(d => d.RoomId == room.Id).Select(static d => new { d.DocumentId, d.Position }).ToListAsync(ct);
                if (held.Exists(d => d.DocumentId == request.DocumentId))
                {
                    return Error.Conflict(Texts.T("Цей документ уже є в угоді."), "deal_room_document_taken");
                }

                if (held.Count >= DealRoomDocument.MaxPerRoom)
                {
                    return Error.Validation(Texts.T("Угода може мати не більше {0} документів.", DealRoomDocument.MaxPerRoom), "deal_room_document_limit");
                }

                var place = held.Count == 0 ? 1 : held.Max(static d => d.Position) + 1;
                var added = new DealRoomDocument(room.Id, request.DocumentId, me, place, timeProvider.GetUtcNow());
                added.ShowDraft(request.ShowsDraft);
                db.DealRoomDocuments.Add(added);
                desk.Record(room.Id, DealRoomEventKind.DocumentAdded, me, documentId: request.DocumentId);
                domainEvents.Raise(new DealRoomDocumentAdded(room.Id, request.DocumentId, me));
                audit.Add(AuditActions.DealRoomDocumentAdded, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»: {number.RegistrationNumber ?? "—"}");
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
    }
}

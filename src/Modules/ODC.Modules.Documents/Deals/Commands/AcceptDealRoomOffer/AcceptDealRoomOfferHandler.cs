using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.AcceptDealRoomOffer;

/// <summary>
/// Creates the document as any other (<see cref="CreateDocumentCommand"/>: the same checks, number, quota and scan), then
/// writes down that the offer became it. The offer is held meanwhile, so it never becomes two documents.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="offers">The rules of the offers.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="documents">Creates the document.</param>
/// <param name="domainEvents">Tells who offered the file.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AcceptDealRoomOfferHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    DealRoomOffers offers,
    IFileStorage storage,
    IRequestHandler<CreateDocumentCommand, Result<Guid>> documents,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<AcceptDealRoomOfferCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(AcceptDealRoomOfferCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindToLeadAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        if (found.Value.Room.State != DealRoomState.Open)
        {
            return DealRoomDesk.Closed();
        }

        if (await db.DealRoomDocuments.CountAsync(d => d.RoomId == request.RoomId, cancellationToken) >= DealRoomDocument.MaxPerRoom)
        {
            return Error.Validation(Texts.T("Угода може мати не більше {0} документів.", DealRoomDocument.MaxPerRoom), "deal_room_document_limit");
        }

        var held = await offers.HoldAsync(request.RoomId, request.OfferId, cancellationToken);
        if (!held.IsSuccess)
        {
            return held.Error;
        }

        var offer = held.Value;
        var created = false;
        try
        {
            await using var content = await storage.OpenReadAsync(offer.StorageKey!, cancellationToken);
            var document = await documents.HandleAsync(
                new CreateDocumentCommand(
                    request.Title,
                    null,
                    request.DocumentTypeId,
                    request.OrganizationUnitId,
                    [],
                    new SignatureChoiceDto(null, null, null),
                    false,
                    new FileUpload(content, offer.FileName, offer.ContentType, offer.Size),
                    request.Fields),
                cancellationToken);
            if (!document.IsSuccess)
            {
                return document.Error;
            }

            created = true;

            // The document is there: what remains is not given up with the request.
            var written = await WriteDownAsync(request.RoomId, offer, document.Value, found.Value.UserId);
            if (!written.IsSuccess)
            {
                return written.Error;
            }

            await offers.DeleteFileAsync(offer.StorageKey!);
            return document.Value;
        }
        finally
        {
            if (!created)
            {
                await offers.ReleaseAsync(offer.Id);
            }
        }
    }

    /// <summary>
    /// Writes down that the offer became a document, and puts the document into the room.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="held">The offer.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="me">The lead.</param>
    /// <returns>The result.</returns>
    private Task<Result> WriteDownAsync(Guid roomId, DealRoomOffer held, Guid documentId, Guid me)
        => desk.ChangeAsync(
            DealRoomPapers.DocumentsLock,
            roomId,
            async ct =>
            {
                var offer = await db.DealRoomOffers.FirstAsync(o => o.Id == held.Id, ct);
                var now = timeProvider.GetUtcNow();
                offer.Accept(documentId, me, now);
                desk.Record(roomId, DealRoomEventKind.OfferAccepted, me, held.SubmittedById, documentId).About(held.FileName);

                // The last place taken meanwhile keeps the document out of the room, not from its author.
                var places = await db.DealRoomDocuments.Where(d => d.RoomId == roomId).Select(static d => d.Position).ToListAsync(ct);
                if (places.Count < DealRoomDocument.MaxPerRoom)
                {
                    db.DealRoomDocuments.Add(new DealRoomDocument(roomId, documentId, me, places.Count == 0 ? 1 : places.Max() + 1, now));
                    desk.Record(roomId, DealRoomEventKind.DocumentAdded, me, documentId: documentId);
                }

                domainEvents.Raise(new DealRoomOfferDecided(roomId, held.Id, held.SubmittedById, true, me));
                audit.Add(AuditActions.DealRoomOfferAccepted, nameof(DealRoom), roomId.ToString(), documentId.ToString());
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            CancellationToken.None);
}

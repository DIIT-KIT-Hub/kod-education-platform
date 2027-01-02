using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.OfferDealRoomFile;

/// <summary>
/// Checks the file as one of a document and stores it among the offered ones.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="offers">The rules of the offers.</param>
/// <param name="files">The space of the files and what becomes of an unsaved one.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="domainEvents">Tells the leads.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class OfferDealRoomFileHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    DealRoomOffers offers,
    DocumentFiles files,
    IFileStorage storage,
    UploadScan scan,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<OfferDealRoomFileCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(OfferDealRoomFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        if (Refusal(found.Value) is { } refusal)
        {
            return refusal;
        }

        if (request.File is not { Length: > 0 } upload)
        {
            return Error.Validation(Texts.T("Додайте файл."));
        }

        if (DocumentFileRules.ResolveDocumentType(upload.FileName) is not { } contentType)
        {
            return Error.Validation(Texts.T("Цей тип файлу не підтримується."));
        }

        if (upload.Length > DocumentFileRules.MaxDocumentSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", DocumentFileRules.MaxDocumentSize / 1024 / 1024));
        }

        if (!await FileSignatures.MatchesAsync(upload.Content, upload.FileName, cancellationToken))
        {
            return FileSignatures.Mismatch(upload.FileName);
        }

        // Told before the file takes room or is scanned; counted again under the lock.
        if (await offers.CheckRoomAsync(request.RoomId, upload.Length, cancellationToken) is { } full)
        {
            return full;
        }

        // The space counts among the documents of the organization, and as the submitter's own.
        var me = found.Value.UserId;
        var reserved = await files.ReserveAsync(me, upload, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        if (await scan.RefuseAsync(upload, "deal-offer", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        var blob = await storage.SaveAsync(upload.Content, DealRoomOffers.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
        var saved = false;
        try
        {
            var result = await SaveAsync(request.RoomId, upload, contentType, blob, cancellationToken);
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            // A failure after the commit leaves an offer that needs its file.
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// Why the user offers nothing in a room: it is closed, or they only keep the deals of its unit without being in it.
    /// </summary>
    /// <param name="view">The room as the user sees it.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? Refusal(DealRoomView view)
    {
        if (view.Place is null)
        {
            return Error.Forbidden(Texts.T("Пропонувати файли можуть лише учасники угоди."));
        }

        return view.Room.State == DealRoomState.Open ? null : DealRoomDesk.Closed();
    }

    /// <summary>
    /// Writes the offer down under the lock of the room's offers.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="upload">The file.</param>
    /// <param name="contentType">Its media type.</param>
    /// <param name="blob">Where it was stored.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the offer.</returns>
    private async Task<Result<Guid>> SaveAsync(Guid roomId, FileUpload upload, string contentType, StoredBlob blob, CancellationToken cancellationToken)
    {
        var id = Guid.Empty;
        var result = await desk.ChangeAsync(
            DealRoomOffers.OffersLock,
            roomId,
            async ct =>
            {
                // The room may have been closed, or the user taken out of it, while the file was scanned.
                var found = await desk.FindAsync(roomId, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                if ((Refusal(found.Value) ?? await offers.CheckRoomAsync(roomId, blob.Size, ct)) is { } refusal)
                {
                    return refusal;
                }

                var me = found.Value.UserId;
                var offer = new DealRoomOffer(roomId, upload.FileName, contentType, blob.StorageKey, blob.Size, blob.Sha256, me, timeProvider.GetUtcNow());
                db.DealRoomOffers.Add(offer);
                desk.Record(roomId, DealRoomEventKind.OfferMade, me, personId: me).About(offer.FileName);
                domainEvents.Raise(new DealRoomOfferMade(roomId, offer.Id, me));
                audit.Add(AuditActions.DealRoomOfferMade, nameof(DealRoom), roomId.ToString());
                await db.SaveChangesAsync(ct);
                id = offer.Id;
                return Result.Success();
            },
            cancellationToken);
        return result.IsSuccess ? id : result.Error;
    }
}

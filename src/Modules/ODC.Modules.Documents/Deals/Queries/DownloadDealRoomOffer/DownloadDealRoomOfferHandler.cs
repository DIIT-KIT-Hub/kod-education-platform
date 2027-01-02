using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.DownloadDealRoomOffer;

/// <summary>
/// Opens the stored file. Whoever may not have it is told the same as of one that does not exist.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DownloadDealRoomOfferHandler(OrganizationDbContext db, DealRoomDesk desk, IFileStorage storage, TimeProvider timeProvider)
    : IRequestHandler<DownloadDealRoomOfferQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(DownloadDealRoomOfferQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var offer = await db.DealRoomOffers.AsNoTracking().FirstOrDefaultAsync(o => o.Id == request.OfferId && o.RoomId == request.RoomId, cancellationToken);
        if (offer?.StorageKey is not { } key || offer.ExpiresAt <= timeProvider.GetUtcNow() || (!found.Value.MayLead && offer.SubmittedById != found.Value.UserId))
        {
            return DealRoomOffers.NotFound();
        }

        return new DownloadableFile(await storage.OpenReadAsync(key, cancellationToken), offer.FileName, offer.ContentType);
    }
}

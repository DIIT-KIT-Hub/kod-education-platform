using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;

/// <summary>
/// Writes the refusal down and deletes the file after it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="offers">The rules of the offers.</param>
/// <param name="domainEvents">Tells who offered the file.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DeclineDealRoomOfferHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    DealRoomOffers offers,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<DeclineDealRoomOfferCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeclineDealRoomOfferCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? file = null;
        var result = await desk.ChangeAsync(
            DealRoomOffers.OffersLock,
            request.RoomId,
            async ct =>
            {
                var found = await desk.FindToLeadAsync(request.RoomId, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var offer = await db.DealRoomOffers.FirstOrDefaultAsync(o => o.Id == request.OfferId && o.RoomId == request.RoomId, ct);
                if (offer is null)
                {
                    return DealRoomOffers.NotFound();
                }

                // One another lead is making a document of is theirs to decide.
                var now = timeProvider.GetUtcNow();
                if (offer.State != DealOfferState.Pending || offer.DecidingUntil > now)
                {
                    return DealRoomOffers.Decided();
                }

                var me = found.Value.UserId;
                file = offer.StorageKey;
                offer.Decline(request.Reason, me, now);
                desk.Record(request.RoomId, DealRoomEventKind.OfferDeclined, me, offer.SubmittedById).About(offer.FileName);
                domainEvents.Raise(new DealRoomOfferDecided(request.RoomId, offer.Id, offer.SubmittedById, false, me));
                audit.Add(AuditActions.DealRoomOfferDeclined, nameof(DealRoom), request.RoomId.ToString());
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
        if (result.IsSuccess && file is not null)
        {
            await offers.DeleteFileAsync(file);
        }

        return result;
    }
}

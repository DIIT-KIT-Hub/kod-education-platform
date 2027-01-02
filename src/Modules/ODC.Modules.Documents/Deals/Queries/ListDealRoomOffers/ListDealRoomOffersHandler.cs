using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomOffers;

/// <summary>
/// Reads the offers and what the user may do with each.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ListDealRoomOffersHandler(OrganizationDbContext db, ICurrentUser currentUser, DealRoomDesk desk, DocumentVisibility visibility, TimeProvider timeProvider)
    : IRequestHandler<ListDealRoomOffersQuery, Result<DealRoomOffersDto>>
{
    /// <summary>
    /// How many decided offers the list holds at most.
    /// </summary>
    public const int MaxDecided = 100;

    /// <inheritdoc />
    public async Task<Result<DealRoomOffersDto>> HandleAsync(ListDealRoomOffersQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (view, now) = (found.Value, timeProvider.GetUtcNow());
        var all = db.DealRoomOffers.AsNoTracking().Include(static o => o.SubmittedBy).Include(static o => o.DecidedBy).Where(o => o.RoomId == request.RoomId);
        var offers = await all
            .Where(o => o.State == DealOfferState.Pending && o.ExpiresAt > now)
            .OrderByDescending(static o => o.SubmittedAt)
            .ThenBy(static o => o.Id)
            .ToListAsync(cancellationToken);
        offers.AddRange(await all
            .Where(static o => o.State != DealOfferState.Pending)
            .OrderByDescending(static o => o.DecidedAt)
            .ThenBy(static o => o.Id)
            .Take(MaxDecided)
            .ToListAsync(cancellationToken));
        var made = offers.Select(static o => o.DocumentId).OfType<Guid>().ToList();
        var seen = await (await visibility.FindAmongAsync(made, cancellationToken)).Select(static d => d.Id).ToListAsync(cancellationToken);
        var isOpen = view.Room.State == DealRoomState.Open;
        var accepts = view.MayLead && isOpen && currentUser.Has(Permissions.Documents.Create);
        return new DealRoomOffersDto(
            offers.ConvertAll(o =>
            {
                var waits = o.State == DealOfferState.Pending;
                var isTold = view.MayLead || o.SubmittedById == view.UserId;
                return new DealRoomOfferDto(
                    o.Id,
                    o.FileName,
                    o.Size,
                    o.State,
                    new UserRefDto(o.SubmittedById, o.SubmittedBy!.FullName, o.SubmittedBy.PhotoId),
                    o.SubmittedAt,
                    waits ? o.ExpiresAt : null,
                    o.DecidedBy is { } decider ? new UserRefDto(decider.Id, decider.FullName, decider.PhotoId) : null,
                    o.DecidedAt,
                    isTold ? o.Reason : null,
                    o.DocumentId is { } document && seen.Contains(document) ? document : null,
                    CanDownload: waits && isTold,
                    CanDecline: waits && view.MayLead,
                    CanAccept: waits && accepts);
            }),
            CanOffer: isOpen && view.Place is not null);
    }
}

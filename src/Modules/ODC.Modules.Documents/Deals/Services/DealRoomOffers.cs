using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The shared rules of the files offered in deal rooms.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DealRoomOffers(OrganizationDbContext db, IFileStorage storage, TimeProvider timeProvider)
{
    /// <summary>
    /// The folder of the offered files in the private storage.
    /// </summary>
    public const string Category = "deals";

    /// <summary>
    /// The lock the waiting files of a room are counted under.
    /// </summary>
    public const string OffersLock = "deal-room-offers";

    /// <summary>
    /// The answer for an offer that is not in the room.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Запропонований файл не знайдено."));

    /// <summary>
    /// The refusal of another file while too many wait.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TooMany()
        => Error.Validation(
            Texts.T("На рішення вже чекає забагато файлів: не більше {0} і не більше {1} МБ разом. Дочекайтеся рішення щодо них.", DealRoomOffer.MaxPending, DealRoomOffer.MaxPendingBytes / 1024 / 1024),
            "deal_room_offer_limit");

    /// <summary>
    /// The refusal of a second decision.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Decided() => Error.Conflict(Texts.T("Щодо цього файлу вже ухвалено рішення або його саме ухвалюють. Оновіть сторінку."), "deal_room_offer_decided");

    /// <summary>
    /// Whether a room has a place for another waiting file.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="size">The size of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckRoomAsync(Guid roomId, long size, CancellationToken cancellationToken)
    {
        var waiting = db.DealRoomOffers.Where(o => o.RoomId == roomId && o.State == DealOfferState.Pending);
        if (await waiting.CountAsync(cancellationToken) >= DealRoomOffer.MaxPending)
        {
            return TooMany();
        }

        var taken = await waiting.SumAsync(static o => (long?)o.Size, cancellationToken) ?? 0;
        return taken + size > DealRoomOffer.MaxPendingBytes ? TooMany() : null;
    }

    /// <summary>
    /// Holds a waiting file for the one who makes a document of it, so two leads never make two.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="offerId">The offer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The offer as it is held (not tracked), or the error.</returns>
    public async Task<Result<DealRoomOffer>> HoldAsync(Guid roomId, Guid offerId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        DateTimeOffset? until = now + DealRoomOffer.DecisionLease;
        var held = await db.DealRoomOffers
            .Where(o => o.Id == offerId && o.RoomId == roomId && o.State == DealOfferState.Pending && o.ExpiresAt > now && (o.DecidingUntil == null || o.DecidingUntil <= now))
            .ExecuteUpdateAsync(set => set.SetProperty(static o => o.DecidingUntil, until), cancellationToken);
        var offer = await db.DealRoomOffers.AsNoTracking().FirstOrDefaultAsync(o => o.Id == offerId && o.RoomId == roomId, cancellationToken);
        if (offer is null)
        {
            return NotFound();
        }

        return held == 1 ? offer : Decided();
    }

    /// <summary>
    /// Gives a held file back: no document was made of it.
    /// </summary>
    /// <param name="offerId">The offer.</param>
    /// <returns>A task.</returns>
    public Task ReleaseAsync(Guid offerId)
        => db.DealRoomOffers
            .Where(o => o.Id == offerId && o.State == DealOfferState.Pending)
            .ExecuteUpdateAsync(static set => set.SetProperty(static o => o.DecidingUntil, (DateTimeOffset?)null), CancellationToken.None);

    /// <summary>
    /// Deletes the stored file of an offer nobody needs any more, after the database agreed.
    /// </summary>
    /// <param name="storageKey">The key of the file.</param>
    /// <returns>A task.</returns>
    public Task DeleteFileAsync(string storageKey) => storage.DeleteAsync(storageKey, CancellationToken.None);
}

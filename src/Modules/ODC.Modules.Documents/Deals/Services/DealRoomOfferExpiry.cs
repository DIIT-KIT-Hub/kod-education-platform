using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// Deletes the offered files of one organization nobody decided on in time, with their rows (scoped). The timeline of the
/// room keeps that they were offered and that their time passed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Writes the timeline.</param>
/// <param name="offers">The rules of the offers.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DealRoomOfferExpiry(OrganizationDbContext db, DealRoomDesk desk, DealRoomOffers offers, IAuditLogger audit, TimeProvider timeProvider)
{
    /// <summary>
    /// The advisory lock of the sweep of an organization's database, so two servers never sweep it together: "ODCDEALO".
    /// </summary>
    private const long LockKey = 0x4F44_4344_4541_4C4F;

    /// <summary>
    /// The most files one sweep deletes (the next one goes on).
    /// </summary>
    private const int BatchSize = 200;

    /// <summary>
    /// Deletes the files whose time is over.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var keys = await ModelRules.InTransactionAsync(db, DeleteDueAsync, cancellationToken);
        foreach (var key in keys)
        {
            await offers.DeleteFileAsync(key);
        }

        return keys.Count;
    }

    /// <summary>
    /// Deletes a batch of the rows.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys of their files.</returns>
    private async Task<List<string>> DeleteDueAsync(CancellationToken cancellationToken)
    {
        // An attempt the execution strategy repeats begins anew.
        db.DiscardChanges();
        audit.Discard();
        if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
        {
            return [];
        }

        // One a lead is making a document of is left to them.
        var now = timeProvider.GetUtcNow();
        var due = await db.DealRoomOffers
            .Where(o => o.State == DealOfferState.Pending && o.ExpiresAt <= now && (o.DecidingUntil == null || o.DecidingUntil <= now))
            .OrderBy(static o => o.ExpiresAt)
            .ThenBy(static o => o.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        foreach (var offer in due)
        {
            db.DealRoomOffers.Remove(offer);
            desk.Record(offer.RoomId, DealRoomEventKind.OfferExpired, null, personId: offer.SubmittedById).About(offer.FileName);
            audit.Add(AuditActions.DealRoomOfferExpired, nameof(DealRoom), offer.RoomId.ToString());
        }

        await db.SaveChangesAsync(cancellationToken);
        return [.. due.Select(static o => o.StorageKey).OfType<string>()];
    }
}

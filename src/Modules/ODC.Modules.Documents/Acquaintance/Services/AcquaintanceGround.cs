using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// What the rounds of acquaintance open to a person and ask of them. Only <see cref="DocumentVisibility"/> decides with it,
/// which never asks it for a guest.
/// </summary>
internal static class AcquaintanceGround
{
    /// <summary>
    /// The places of a person in rounds that open the document to them: while the round asks them, and for good what they
    /// acknowledged. A person a closed round no longer waits for sees nothing by it. Only a completed document is shown so.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The places.</returns>
    public static IQueryable<AcquaintanceEntry> EntriesOpening(OrganizationDbContext db, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(db);
        var rounds = db.AcquaintanceRounds;
        var documents = db.Documents;
        return db.AcquaintanceEntries
            .Where(e => e.MemberId == userId
                && (e.State == AcquaintanceEntryState.Acknowledged || rounds.Any(r => r.Id == e.RoundId && r.State == AcquaintanceRoundState.Open))
                && documents.Any(d => d.Id == e.DocumentId
                    && (d.Status == DocumentStatus.Signed || d.Status == DocumentStatus.Approved || d.Status == DocumentStatus.Annulled || d.Status == DocumentStatus.Archived)));
    }

    /// <summary>
    /// The open rounds that wait for a person; an annulled document asks nobody.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The rounds.</returns>
    public static IQueryable<AcquaintanceRound> RoundsAwaiting(OrganizationDbContext db, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(db);
        var entries = db.AcquaintanceEntries;
        var documents = db.Documents;
        return db.AcquaintanceRounds.Where(r => r.State == AcquaintanceRoundState.Open
            && documents.Any(d => d.Id == r.DocumentId && d.AnnulledAt == null)
            && entries.Any(e => e.RoundId == r.Id && e.MemberId == userId && e.State == AcquaintanceEntryState.Pending));
    }
}

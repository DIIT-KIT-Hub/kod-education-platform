using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// Reads rounds with their numbers.
/// </summary>
internal static class AcquaintanceRounds
{
    /// <summary>
    /// The rounds of a document, the newest first, with their numbers.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="documentId">The document.</param>
    /// <returns>The query.</returns>
    public static IQueryable<AcquaintanceRoundDto> Of(OrganizationDbContext db, Guid documentId)
    {
        ArgumentNullException.ThrowIfNull(db);
        var entries = db.AcquaintanceEntries;
        var members = db.Members;
        return db.AcquaintanceRounds
            .Where(r => r.DocumentId == documentId)
            .OrderByDescending(static r => r.StartedAt)
            .ThenByDescending(static r => r.Id)
            .Select(r => new AcquaintanceRoundDto(
                r.Id,
                r.State,
                members.Where(m => m.Id == r.StartedById).Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName, m.PhotoId)).First(),
                r.StartedAt,
                r.DueAt,
                r.Note,
                r.RequiresSignature,
                r.ClosedAt,
                r.CompletedAt,
                entries.Count(e => e.RoundId == r.Id),
                entries.Count(e => e.RoundId == r.Id && e.State == AcquaintanceEntryState.Acknowledged)));
    }
}

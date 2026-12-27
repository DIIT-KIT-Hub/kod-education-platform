using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Finds the documents a document may repeat: of the same counterparty, with the same number of theirs. A registration
/// already refuses the very same number and day; this one also tells of the same number with another day or amount.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees and how.</param>
internal sealed class DuplicateCheck(OrganizationDbContext db, DocumentVisibility visibility)
{
    /// <summary>
    /// How many of the newest documents of the counterparties are compared.
    /// </summary>
    private const int MaxCompared = 500;

    /// <summary>
    /// How many documents one answer names.
    /// </summary>
    private const int MaxNamed = 5;

    /// <summary>
    /// Finds them.
    /// </summary>
    /// <param name="document">The document with its type.</param>
    /// <param name="counterparties">The counterparties it names.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents the reader sees, the likeliest first.</returns>
    public async Task<IReadOnlyList<PossibleDuplicateDto>> FindAsync(Document document, IReadOnlyList<Guid> counterparties, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(counterparties);
        if (counterparties.Count == 0 || document.DocumentType is not { } type)
        {
            return [];
        }

        var registered = await ReadRegisteredAsync([document.Id], cancellationToken);
        var own = Complete(ConfirmedFacts.Of(type.Fields, document.Fields), registered.GetValueOrDefault(document.Id));
        if (string.IsNullOrEmpty(own.Number))
        {
            return [];
        }

        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var naming = db.DocumentCounterparties.AsNoTracking().Where(c => counterparties.Contains(c.CounterpartyId)).Select(static c => c.DocumentId);
        var others = await (await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().IgnoreAutoIncludes(), cancellationToken))
            .Where(d => d.Id != document.Id && naming.Contains(d.Id) && !withheld.Contains(d.Id))
            .Where(static d => d.AnnulledAt == null && d.Status != DocumentStatus.Rejected && d.ArchivedFrom != DocumentStatus.Rejected)
            .OrderByDescending(static d => d.CreatedAt)
            .Take(MaxCompared)
            .Select(static d => new { d.Id, d.RegistrationNumber, d.Title, d.Fields, Definitions = d.DocumentType!.Fields })
            .ToListAsync(cancellationToken);
        var facts = await ReadRegisteredAsync(others.ConvertAll(static d => d.Id), cancellationToken);
        return
        [
            .. others
                .Select(d => (Document: d, Facts: Complete(ConfirmedFacts.Of(d.Definitions, d.Fields), facts.GetValueOrDefault(d.Id))))
                .Where(o => string.Equals(o.Facts.Number, own.Number, StringComparison.OrdinalIgnoreCase))
                .Select(o => new PossibleDuplicateDto(o.Document.Id, o.Document.RegistrationNumber, o.Document.Title, IsSame(own, o.Facts)))
                .OrderByDescending(static d => d.IsSame)
                .Take(MaxNamed),
        ];
    }

    /// <summary>
    /// Whether nothing known of two documents of one number tells them apart.
    /// </summary>
    /// <param name="own">The one.</param>
    /// <param name="other">The other.</param>
    /// <returns>Whether nothing does.</returns>
    internal static bool IsSame(ConfirmedFacts own, ConfirmedFacts other)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(other);
        return (own.Day is null || other.Day is null || own.Day == other.Day) && (own.Amount is null || other.Amount is null || own.Amount == other.Amount);
    }

    /// <summary>
    /// Adds what the registration of a document says to what its fields say.
    /// </summary>
    /// <param name="facts">What the fields say.</param>
    /// <param name="registered">The number and the day of the correspondent, if it is registered.</param>
    /// <returns>The facts.</returns>
    private static ConfirmedFacts Complete(ConfirmedFacts facts, (string? Number, DateOnly? Day) registered)
        => facts with { Number = facts.Number ?? registered.Number, Day = facts.Day ?? registered.Day };

    /// <summary>
    /// The numbers and the days of the correspondents of registered documents.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those of the documents that have any.</returns>
    private async Task<Dictionary<Guid, (string? Number, DateOnly? Day)>> ReadRegisteredAsync(List<Guid> documents, CancellationToken cancellationToken)
    {
        var rows = await db.DocumentRegistrations.AsNoTracking()
            .Where(r => documents.Contains(r.DocumentId) && r.CorrespondentNumber != null)
            .Select(static r => new { r.DocumentId, r.CorrespondentNumber, r.CorrespondentDate })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(static r => r.DocumentId, static r => (r.CorrespondentNumber, r.CorrespondentDate));
    }
}

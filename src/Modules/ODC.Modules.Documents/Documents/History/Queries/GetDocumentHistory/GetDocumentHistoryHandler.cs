using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Deadlines.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;

/// <summary>
/// Reads the document with the audit entries about it and names the actors by their profiles as they are now.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="access">How much of the document the user reads.</param>
/// <param name="visibility">Whether the user is a guest, who is told nothing of the resolutions and the skipped stages, and whether they are shown the card of the contract.</param>
internal sealed class GetDocumentHistoryHandler(OrganizationDbContext db, PositionDirectory directory, DocumentAccess access, DocumentVisibility visibility)
    : IRequestHandler<GetDocumentHistoryQuery, Result<DocumentHistoryDto>>
{
    /// <summary>
    /// How many audit entries are read, the newest first (each may carry a record of up to 64 KB).
    /// </summary>
    private const int MaxEntries = 200;

    /// <inheritdoc />
    public async Task<Result<DocumentHistoryDto>> HandleAsync(GetDocumentHistoryQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (await access.FindAsync(id, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var document = await db.FirstOrDefaultSplitAsync(
            db.Documents
                .AsNoTracking()
                .Include(static d => d.Signers)
                .Include(static d => d.Signatures)
                .Include(static d => d.AnnulledSignatures)
                .Include(static d => d.Refusals)
                .Include(static d => d.DocumentType)
                .Include(static d => d.SentVersion),
            d => d.Id == id,
            cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        var entityId = id.ToString();
        var entries = await db.AuditEntries.AsNoTracking()
            .Where(e => e.EntityType == nameof(Document) && e.EntityId == entityId && HistoryTimeline.Actions.Contains(e.Action))
            .OrderByDescending(static e => e.OccurredAt)
            .ThenByDescending(static e => e.Id)
            .Take(MaxEntries + 1)
            .Select(static e => new HistoryEntry(
                e.Action,
                e.OccurredAt,
                e.UserId,
                HistoryTimeline.WithChanges.Contains(e.Action) ? e.Changes : null))
            .ToListAsync(cancellationToken);
        var isTruncated = entries.Count > MaxEntries;
        var deadlines = await db.DocumentDeadlineChanges.AsNoTracking()
            .Where(c => c.DocumentId == id)
            .OrderByDescending(static c => c.ChangedAt)
            .Take(MaxEntries)
            .ToListAsync(cancellationToken);
        var registration = await db.DocumentRegistrations.AsNoTracking().FirstOrDefaultAsync(r => r.DocumentId == id, cancellationToken);
        var events = HistoryTimeline.Of(document, [.. entries.Take(MaxEntries)], reading.Since, deadlines, registration, await ReadContractAsync(document, cancellationToken));
        if (visibility.IsGuest)
        {
            events.RemoveAll(static e => e.Type == DocumentHistoryEventType.StageSkipped || HistoryTimeline.IsOfResolution(e.Type));
        }

        // The names come from the profiles, never from the entries: a person whose data was erased is not named here.
        var actorIds = events.SelectMany(static e => new[] { e.ActorId, e.OnBehalfOf, e.ReplacedBy }).OfType<Guid>().Distinct().ToList();
        var actors = await db.Members.AsNoTracking()
            .Where(m => actorIds.Contains(m.Id))
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .ToDictionaryAsync(static m => m.Id, cancellationToken);
        foreach (var (invited, name) in HistoryTimeline.InvitedNames(document))
        {
            actors[invited] = new UserRefDto(invited, name, null);
        }

        var positions = await directory.GetPrimaryAsync(actorIds, cancellationToken);
        return new DocumentHistoryDto(
            [.. events.Select(e => ToDto(e, actors, positions))],
            reading.IsWhole,
            isTruncated && reading.IsWhole);
    }

    /// <summary>
    /// What became of the contract of the document: the changes of its terms, those of one moment as one event, and its
    /// closing. Whoever is not shown the card is told nothing of it.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The events.</returns>
    private async Task<List<HistoryEvent>> ReadContractAsync(Document document, CancellationToken cancellationToken)
    {
        if (visibility.IsGuest || !ContractDesk.HasCard(document) || await visibility.FindShownVersionAsync(document, cancellationToken) is not null)
        {
            return [];
        }

        var changes = await db.ContractTermChanges.AsNoTracking()
            .Where(c => c.DocumentId == document.Id)
            .GroupBy(static c => new { c.ChangedAt, c.UserId })
            .Select(static g => new { g.Key.ChangedAt, g.Key.UserId })
            .OrderByDescending(static c => c.ChangedAt)
            .Take(MaxEntries)
            .ToListAsync(cancellationToken);
        var events = changes.ConvertAll(static c => new HistoryEvent(DocumentHistoryEventType.ContractTermsChanged, c.ChangedAt, c.UserId));
        var closing = await db.ContractTerms.AsNoTracking()
            .Where(t => t.DocumentId == document.Id && t.ClosedAt != null)
            .Select(static t => new { t.ClosedAt, t.ClosedById })
            .FirstOrDefaultAsync(cancellationToken);
        if (closing is { ClosedAt: { } moment })
        {
            events.Add(new HistoryEvent(DocumentHistoryEventType.ContractClosed, moment, closing.ClosedById));
        }

        return events;
    }

    /// <summary>
    /// Names the actor of an event.
    /// </summary>
    /// <param name="happened">The event.</param>
    /// <param name="actors">The people by their identifiers.</param>
    /// <param name="positions">Their positions.</param>
    /// <returns>The event as it is shown.</returns>
    private static DocumentHistoryEventDto ToDto(HistoryEvent happened, Dictionary<Guid, UserRefDto> actors, Dictionary<Guid, HeldPosition> positions)
    {
        var actor = happened.ActorId is { } id ? actors.GetValueOrDefault(id) : null;
        string? NameOf(Guid? person) => person is { } named ? actors.GetValueOrDefault(named)?.FullName : null;
        var position = actor is null ? null : positions.GetValueOrDefault(actor.Id)?.InUnit;
        return new DocumentHistoryEventDto(happened.Type, happened.Moment, actor, position, happened.Reason, happened.Count, happened.DueAt, happened.Note, NameOf(happened.OnBehalfOf), NameOf(happened.ReplacedBy));
    }
}

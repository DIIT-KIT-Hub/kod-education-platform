using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Documents.History.Services;

/// <summary>
/// Turns a document and the audit entries about it into its history. Only the kind of an event, its moment and its actor
/// leave an entry: never its details or what the record of its changes holds.
/// </summary>
internal static class HistoryTimeline
{
    /// <summary>
    /// The audit actions the history reads (a list of its own: a new action shows nothing until it is added).
    /// </summary>
    public static readonly IReadOnlyList<string> Actions =
    [
        AuditActions.DocumentCreated,
        AuditActions.DocumentUpdated,
        AuditActions.DocumentSubmitted,
        AuditActions.DocumentWithdrawn,
        AuditActions.DocumentApproved,
        AuditActions.DocumentAcknowledged,
        AuditActions.DocumentArchived,
        AuditActions.DocumentRestored,
    ];

    /// <summary>
    /// How far the entry of a sending may stand from the moment the document keeps of it.
    /// </summary>
    private static readonly TimeSpan SameMoment = TimeSpan.FromMinutes(1);

    /// <summary>
    /// What a participant's decision, and the opening of a stage with its deadline, change of a place on the route: no change
    /// of the route.
    /// </summary>
    private static readonly HashSet<string> Decisions =
    [
        nameof(DocumentSigner.Status),
        nameof(DocumentSigner.DecidedAt),
        nameof(DocumentSigner.Comment),
        nameof(DocumentSigner.WaitingSince),
        nameof(DocumentSigner.DueAt),
    ];

    /// <summary>
    /// The properties of a document its author sets on the form, the route and the file aside.
    /// </summary>
    private static readonly HashSet<string> Details =
    [
        nameof(Document.Title),
        nameof(Document.Description),
        nameof(Document.DocumentTypeId),
        nameof(Document.Fields),
        nameof(Document.OrganizationUnitId),
        nameof(Document.SignatureFormat),
        nameof(Document.SignaturePackaging),
        nameof(Document.SignatureLevel),
        nameof(Document.SignatureInternational),
    ];

    /// <summary>
    /// Collects the events of a document, the newest first.
    /// </summary>
    /// <param name="document">The document with its route, signatures, annulled signatures and refusals.</param>
    /// <param name="entries">The audit entries about it of <see cref="Actions"/>.</param>
    /// <param name="since">
    /// The admission of a participant, who reads only the sending, the signatures, the other decisions, the refusals, the moved
    /// deadlines and the completion since then; <see langword="null"/> for everything.
    /// </param>
    /// <param name="deadlines">The changes of its deadlines.</param>
    /// <returns>The events.</returns>
    public static List<HistoryEvent> Of(Document document, IReadOnlyCollection<HistoryEntry> entries, DateTimeOffset? since, IReadOnlyCollection<DocumentDeadlineChange> deadlines)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(deadlines);
        List<HistoryEvent> events = [.. OfEntries(document, entries), .. OfSignatures(document), .. OfRefusals(document)];

        events.AddRange(deadlines.Select(static c => new HistoryEvent(DocumentHistoryEventType.DeadlineMoved, c.ChangedAt, c.UserId, DueAt: c.DueAt, Note: c.Reason)));

        // The document itself knows its last sending: the trail may have been archived, and a document sent as it was
        // created has no entry of its own for it.
        if (document.SubmittedAt is { } submitted && !events.Exists(e => e.Type == DocumentHistoryEventType.Sent && (e.Moment - submitted).Duration() < SameMoment))
        {
            events.Add(new HistoryEvent(DocumentHistoryEventType.Sent, submitted, document.AuthorId));
        }

        // The route knows the decisions that stand: the trail may have been archived.
        foreach (var decision in OfDecisions(document))
        {
            if (!events.Exists(e => e.Type == decision.Type && e.ActorId == decision.ActorId && (e.Moment - decision.Moment).Duration() < SameMoment))
            {
                events.Add(decision);
            }
        }

        if (document.CompletedAt is { } completed && (IsComplete(document.Status) || (document.ArchivedFrom is { } before && IsComplete(before))))
        {
            events.Add(new HistoryEvent(DocumentHistoryEventType.Completed, completed, null));
        }

        if (since is { } admitted)
        {
            events.RemoveAll(e => e.Moment < admitted || !IsForParticipants(e.Type));
        }

        return [.. events.OrderByDescending(static e => e.Moment).ThenByDescending(static e => e.Type)];
    }

    /// <summary>
    /// What the author changed, by the record of an entry's changes: the file, the route, the details.
    /// </summary>
    /// <param name="changes">The record (JSON).</param>
    /// <returns>The kinds of events; none when nothing the history tells of changed.</returns>
    internal static IReadOnlyList<DocumentHistoryEventType> Classify(string? changes)
    {
        if (string.IsNullOrEmpty(changes))
        {
            return [];
        }

        var record = AuditChange.ReadAll(changes);
        var types = new List<DocumentHistoryEventType>();
        var ofDocument = record.Where(static c => c is { Entity: nameof(Document), State: AuditChangeState.Modified }).SelectMany(static c => c.Changed ?? []).ToList();
        if (ofDocument.Exists(static p => p.StartsWith($"{nameof(Document.File)}.", StringComparison.Ordinal)))
        {
            types.Add(DocumentHistoryEventType.FileReplaced);
        }

        if (record.Any(ChangesRoute))
        {
            types.Add(DocumentHistoryEventType.RouteChanged);
        }

        // A record that was cut or cannot be read still tells that something changed.
        if (ofDocument.Exists(Details.Contains) || (types.Count == 0 && (record.Count == 0 || record.Any(static c => c.State == AuditChangeState.Truncated))))
        {
            types.Add(DocumentHistoryEventType.DetailsChanged);
        }

        return types;
    }

    /// <summary>
    /// Whether a change is one of the route: a person put on it or taken off it, or their place changed.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>Whether it is.</returns>
    private static bool ChangesRoute(AuditChange change)
        => change.Entity == nameof(DocumentSigner)
            && (change.State is AuditChangeState.Added or AuditChangeState.Deleted || (change.Changed ?? []).Any(static p => !Decisions.Contains(p)));

    /// <summary>
    /// Whether a participant is told of an event: never of the author's drafts.
    /// </summary>
    /// <param name="type">The event.</param>
    /// <returns>Whether they are.</returns>
    private static bool IsForParticipants(DocumentHistoryEventType type)
        => type is DocumentHistoryEventType.Sent or DocumentHistoryEventType.Signed or DocumentHistoryEventType.Approved or DocumentHistoryEventType.Acknowledged
            or DocumentHistoryEventType.Refused or DocumentHistoryEventType.Completed or DocumentHistoryEventType.DeadlineMoved;

    /// <summary>
    /// Whether a status is that of a route that came to its end: signed or approved.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsComplete(DocumentStatus status) => status is DocumentStatus.Signed or DocumentStatus.Approved;

    /// <summary>
    /// The approvals and acknowledgements that stand on the route.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The events.</returns>
    private static IEnumerable<HistoryEvent> OfDecisions(Document document)
        => document.Signers
            .Where(static s => s is { Status: SignerStatus.Approved or SignerStatus.Acknowledged, DecidedAt: not null })
            .Select(static s => new HistoryEvent(
                s.Status == SignerStatus.Approved ? DocumentHistoryEventType.Approved : DocumentHistoryEventType.Acknowledged,
                s.DecidedAt!.Value,
                s.UserId));

    /// <summary>
    /// The events the audit trail tells of.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The events.</returns>
    private static IEnumerable<HistoryEvent> OfEntries(Document document, IReadOnlyCollection<HistoryEntry> entries)
    {
        yield return new HistoryEvent(DocumentHistoryEventType.Created, document.CreatedAt, document.AuthorId);
        foreach (var entry in entries)
        {
            switch (entry.Action)
            {
                case AuditActions.DocumentCreated when WasSentAtOnce(entry.Changes):
                case AuditActions.DocumentSubmitted:
                    yield return new HistoryEvent(DocumentHistoryEventType.Sent, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentUpdated:
                    foreach (var type in Classify(entry.Changes))
                    {
                        yield return new HistoryEvent(type, entry.OccurredAt, entry.UserId);
                    }

                    break;
                case AuditActions.DocumentWithdrawn:
                    yield return new HistoryEvent(DocumentHistoryEventType.Withdrawn, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentApproved:
                    yield return new HistoryEvent(DocumentHistoryEventType.Approved, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentAcknowledged:
                    yield return new HistoryEvent(DocumentHistoryEventType.Acknowledged, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentArchived:
                    yield return new HistoryEvent(DocumentHistoryEventType.Archived, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentRestored:
                    yield return new HistoryEvent(DocumentHistoryEventType.Restored, entry.OccurredAt, entry.UserId);
                    break;
            }
        }
    }

    /// <summary>
    /// Whether a document was sent as it was created (that request writes one entry).
    /// </summary>
    /// <param name="changes">The record of the creation's changes.</param>
    /// <returns>Whether it was.</returns>
    private static bool WasSentAtOnce(string? changes)
        => AuditChange.ReadAll(changes).Any(static c => c is { Entity: nameof(Document), State: AuditChangeState.Added }
            && c.After?.GetValueOrDefault(nameof(Document.SubmittedAt)) is not null);

    /// <summary>
    /// The signatures made, those that stopped counting too, and the annulments (one event per change that annulled
    /// some).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The events.</returns>
    private static IEnumerable<HistoryEvent> OfSignatures(Document document)
        =>
        [
            .. document.Signatures.Select(static s => new HistoryEvent(DocumentHistoryEventType.Signed, s.SignedAt, s.UserId)),
            .. document.AnnulledSignatures.Select(static s => new HistoryEvent(DocumentHistoryEventType.Signed, s.SignedAt, s.UserId)),
            .. document.AnnulledSignatures
                .GroupBy(static s => (s.AnnulledAt, s.Reason))
                .Select(g => new HistoryEvent(DocumentHistoryEventType.SignaturesAnnulled, g.Key.AnnulledAt, document.AuthorId, g.Key.Reason, g.Count())),
        ];

    /// <summary>
    /// The refusals: those of the route as it is and those a change of the document outlived.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The events.</returns>
    private static IEnumerable<HistoryEvent> OfRefusals(Document document)
        => document.Refusals.Select(static r => (r.UserId, Moment: r.RefusedAt))
            .Concat(document.Signers.Where(static s => s is { Status: SignerStatus.Rejected, DecidedAt: not null }).Select(static s => (s.UserId, Moment: s.DecidedAt!.Value)))
            .Distinct()
            .Select(static r => new HistoryEvent(DocumentHistoryEventType.Refused, r.Moment, r.UserId));
}

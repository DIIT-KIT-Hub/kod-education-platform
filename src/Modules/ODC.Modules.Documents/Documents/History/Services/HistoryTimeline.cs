using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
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
        AuditActions.DocumentAnnulmentStarted,
        AuditActions.DocumentAnnulmentDeclined,
        AuditActions.DocumentAnnulled,
        AuditActions.DocumentReassigned,
        AuditActions.ResolutionCreated,
        AuditActions.ResolutionSigned,
        AuditActions.ResolutionDelegated,
        AuditActions.ResolutionReported,
        AuditActions.ResolutionAccepted,
        AuditActions.ResolutionReturned,
        AuditActions.ResolutionCancelled,
        AuditActions.ResolutionDueMoved,
        AuditActions.ResolutionControlChanged,
        AuditActions.ResolutionAssigneesChanged,
    ];

    /// <summary>
    /// The actions the record of whose changes is read: what the author changed, and whose places on the route a decision
    /// or a replacement was about.
    /// </summary>
    public static readonly IReadOnlyList<string> WithChanges =
    [
        AuditActions.DocumentCreated,
        AuditActions.DocumentUpdated,
        AuditActions.DocumentApproved,
        AuditActions.DocumentAcknowledged,
        AuditActions.DocumentReassigned,
    ];

    /// <summary>
    /// The actions the timeline of a deal room reads (<see cref="IsForRoom"/>).
    /// </summary>
    public static readonly IReadOnlyList<string> RoomActions =
    [
        AuditActions.DocumentCreated,
        AuditActions.DocumentSubmitted,
        AuditActions.DocumentApproved,
        AuditActions.DocumentAcknowledged,
        AuditActions.DocumentAnnulmentStarted,
        AuditActions.DocumentAnnulmentDeclined,
        AuditActions.DocumentAnnulled,
    ];

    /// <summary>
    /// The events of the resolutions by their audit actions.
    /// </summary>
    private static readonly Dictionary<string, DocumentHistoryEventType> Resolutions = new(StringComparer.Ordinal)
    {
        [AuditActions.ResolutionCreated] = DocumentHistoryEventType.ResolutionCreated,
        [AuditActions.ResolutionSigned] = DocumentHistoryEventType.ResolutionSigned,
        [AuditActions.ResolutionDelegated] = DocumentHistoryEventType.ResolutionDelegated,
        [AuditActions.ResolutionReported] = DocumentHistoryEventType.ResolutionReported,
        [AuditActions.ResolutionAccepted] = DocumentHistoryEventType.ResolutionAccepted,
        [AuditActions.ResolutionReturned] = DocumentHistoryEventType.ResolutionReturned,
        [AuditActions.ResolutionCancelled] = DocumentHistoryEventType.ResolutionCancelled,
        [AuditActions.ResolutionDueMoved] = DocumentHistoryEventType.ResolutionDueMoved,
        [AuditActions.ResolutionControlChanged] = DocumentHistoryEventType.ResolutionControlChanged,
        [AuditActions.ResolutionAssigneesChanged] = DocumentHistoryEventType.ResolutionAssigneesChanged,
    };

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
        nameof(DocumentSigner.ActedById),
    ];

    /// <summary>
    /// What the opening of a step addressed to a position or a group changes of it.
    /// </summary>
    private static readonly HashSet<string> Opening = [nameof(DocumentRouteAddress.ResolvedAt), nameof(DocumentRouteAddress.UnfilledSince)];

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
    ];

    /// <summary>
    /// Collects the events of a document, the newest first.
    /// </summary>
    /// <param name="document">The document with its route, signatures, annulled signatures and refusals.</param>
    /// <param name="entries">The audit entries about it of <see cref="Actions"/>.</param>
    /// <param name="since">
    /// The admission of a participant, who reads only the sending, the signatures, the other decisions, the refusals, the moved
    /// deadlines, the registration, the completion and the annulment since then; <see langword="null"/> for everything.
    /// </param>
    /// <param name="deadlines">The changes of its deadlines.</param>
    /// <param name="registration">What a journal says of it, if one holds it.</param>
    /// <param name="contract">What became of its contract: the changes of the terms and the closing.</param>
    /// <returns>The events.</returns>
    public static List<HistoryEvent> Of(Document document, IReadOnlyCollection<HistoryEntry> entries, DateTimeOffset? since, IReadOnlyCollection<DocumentDeadlineChange> deadlines, DocumentRegistration? registration, IReadOnlyCollection<HistoryEvent>? contract = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(deadlines);
        List<HistoryEvent> events = [.. OfEntries(document, entries), .. OfSignatures(document), .. OfRefusals(document)];

        events.AddRange(deadlines.Select(static c => new HistoryEvent(DocumentHistoryEventType.DeadlineMoved, c.ChangedAt, c.UserId, DueAt: c.DueAt, Note: c.Reason)));
        events.AddRange(contract ?? []);
        events.AddRange(OfSkipped(document));

        if (registration is not null)
        {
            events.Add(new HistoryEvent(DocumentHistoryEventType.Registered, registration.RegisteredAt, registration.RegisteredById));
        }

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

        // The document knows since when it is annulled: the trail may have been archived.
        if (document.AnnulledAt is { } annulled && !events.Exists(static e => e.Type == DocumentHistoryEventType.Annulled))
        {
            events.Add(new HistoryEvent(DocumentHistoryEventType.Annulled, annulled, null));
        }

        // Nothing happens to a document before it is created, but the moments of one request are read from the clock one
        // after another: a sending made with the creation stood some microseconds before it, and the history, the newest
        // first, told of a document sent and then created. An imported one is another matter: its signatures are older.
        var created = events.FindIndex(static e => e.Type == DocumentHistoryEventType.Created);
        if (created >= 0)
        {
            var earliest = events.Min(static e => e.Moment);
            if (earliest < events[created].Moment)
            {
                events[created] = events[created] with { Moment = earliest };
            }
        }

        if (since is { } admitted)
        {
            events.RemoveAll(e => e.Moment < admitted || !IsForParticipants(e.Type));
        }

        return [.. events.OrderByDescending(static e => e.Moment).ThenByDescending(static e => e.Type)];
    }

    /// <summary>
    /// What the people without an account are called who acted on a document: those on its route, and those whose signatures
    /// and refusals outlived their place on it.
    /// </summary>
    /// <param name="document">The document with its signatures, annulled signatures and refusals.</param>
    /// <returns>The names by the identifiers the events carry.</returns>
    internal static Dictionary<Guid, string> InvitedNames(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var names = document.InvitedSigners.ToDictionary(static i => i.Id, static i => i.Name);
        var acted = document.Refusals.Select(static r => (Id: r.InvitedSignerId, Name: r.InvitedName))
            .Concat(document.AnnulledSignatures.Select(static s => (Id: s.InvitedSignerId, Name: s.InvitedName)))
            .Concat(document.Signatures.Select(static s => (Id: s.InvitedSignerId, Name: s.InvitedName)));
        foreach (var (id, name) in acted)
        {
            if (id is { } invited && name is not null)
            {
                names[invited] = name;
            }
        }

        return names;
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

        if (record.Any(ChangesRoute) || ofDocument.Contains(nameof(Document.ConditionalStages)))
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
    /// Whether an event is one of a resolution on the document: none of a guest's business.
    /// </summary>
    /// <param name="type">The event.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsOfResolution(DocumentHistoryEventType type) => Resolutions.ContainsValue(type);

    /// <summary>
    /// Whether the members of a deal room are told of an event of its document: where it stands on its route and what was
    /// decided, nothing of the organization's own work on it.
    /// </summary>
    /// <param name="type">The event.</param>
    /// <returns>Whether they are.</returns>
    internal static bool IsForRoom(DocumentHistoryEventType type)
        => type is DocumentHistoryEventType.Sent or DocumentHistoryEventType.Signed or DocumentHistoryEventType.Sealed or DocumentHistoryEventType.Approved or DocumentHistoryEventType.Acknowledged
            or DocumentHistoryEventType.Refused or DocumentHistoryEventType.Completed
            or DocumentHistoryEventType.AnnulmentStarted or DocumentHistoryEventType.AnnulmentDeclined or DocumentHistoryEventType.Annulled;

    /// <summary>
    /// Whether a change is one of the route: a person, a position or a group put on it or taken off it, or their place
    /// changed. The people a position or a group led to are none of the author's changes.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>Whether it is.</returns>
    private static bool ChangesRoute(AuditChange change)
    {
        var allowed = change.Entity == nameof(DocumentRouteAddress) ? Opening : Decisions;
        if (change.Entity is not (nameof(DocumentSigner) or nameof(DocumentRouteAddress) or nameof(InvitedSigner)) || (change.After ?? change.Before)?.GetValueOrDefault(nameof(DocumentSigner.AddressId)) is not null)
        {
            return false;
        }

        return change.State is AuditChangeState.Added or AuditChangeState.Deleted || (change.Changed ?? []).Any(p => !allowed.Contains(p));
    }

    /// <summary>
    /// The absent participant in whose place somebody decided, by the record of the decision.
    /// </summary>
    /// <param name="entry">The entry of an approval or an acknowledgement.</param>
    /// <returns>The participant, or <see langword="null"/> when the actor decided their own step.</returns>
    private static Guid? AbsentOf(HistoryEntry entry)
    {
        var decided = AuditChange.ReadAll(entry.Changes).FirstOrDefault(c => c is { Entity: nameof(DocumentSigner), After: { } after }
            && (c.Changed ?? []).Contains(nameof(DocumentSigner.ActedById))
            && after.GetValueOrDefault(nameof(DocumentSigner.Status)) is nameof(SignerStatus.Approved) or nameof(SignerStatus.Acknowledged));
        return Guid.TryParse(decided?.After?.GetValueOrDefault(nameof(DocumentSigner.UserId)), out var participant) ? participant : null;
    }

    /// <summary>
    /// The replacement an entry records: who was on the route and who is now.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The event.</returns>
    private static HistoryEvent ReplacementOf(HistoryEntry entry)
    {
        var place = AuditChange.ReadAll(entry.Changes).FirstOrDefault(static c => c.Entity == nameof(DocumentSigner) && (c.Changed ?? []).Contains(nameof(DocumentSigner.UserId)));
        Guid? replaced = Guid.TryParse(place?.Before?.GetValueOrDefault(nameof(DocumentSigner.UserId)), out var before) ? before : null;
        Guid? replacement = Guid.TryParse(place?.After?.GetValueOrDefault(nameof(DocumentSigner.UserId)), out var after) ? after : null;
        return new HistoryEvent(DocumentHistoryEventType.Reassigned, entry.OccurredAt, entry.UserId, OnBehalfOf: replaced, ReplacedBy: replacement);
    }

    /// <summary>
    /// Whether a participant is told of an event: never of the author's drafts.
    /// </summary>
    /// <param name="type">The event.</param>
    /// <returns>Whether they are.</returns>
    private static bool IsForParticipants(DocumentHistoryEventType type)
        => type is DocumentHistoryEventType.Sent or DocumentHistoryEventType.Signed or DocumentHistoryEventType.Sealed or DocumentHistoryEventType.Approved or DocumentHistoryEventType.Acknowledged
            or DocumentHistoryEventType.Refused or DocumentHistoryEventType.Completed or DocumentHistoryEventType.DeadlineMoved or DocumentHistoryEventType.Reassigned
            or DocumentHistoryEventType.StageSkipped or DocumentHistoryEventType.Registered or DocumentHistoryEventType.ContractTermsChanged or DocumentHistoryEventType.ContractClosed
            or DocumentHistoryEventType.AnnulmentStarted or DocumentHistoryEventType.AnnulmentDeclined or DocumentHistoryEventType.Annulled
            || IsOfResolution(type);

    /// <summary>
    /// Whether a status is that of a route that came to its end: signed or approved, annulled later or not.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsComplete(DocumentStatus status) => status is DocumentStatus.Signed or DocumentStatus.Approved or DocumentStatus.Annulled;

    /// <summary>
    /// The stages skipped at the last sending; those of an earlier one are told by the audit trail alone.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The events.</returns>
    private static IEnumerable<HistoryEvent> OfSkipped(Document document)
        => document.SubmittedAt is not { } submitted
            ? []
            : (document.SentVersion?.ConditionalStages ?? document.ConditionalStages)
                .Where(static s => s.Skipped is not null)
                .Select(s => new HistoryEvent(DocumentHistoryEventType.StageSkipped, submitted, document.AuthorId, Count: s.Stage, Note: SkippedStageText.Describe(s.Skipped!)));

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
                s.SubstituteId ?? s.UserId,
                OnBehalfOf: s.SubstituteId is null ? null : s.UserId));

    /// <summary>
    /// The events the audit trail tells of.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The events.</returns>
    private static IEnumerable<HistoryEvent> OfEntries(Document document, IReadOnlyCollection<HistoryEntry> entries)
    {
        yield return new HistoryEvent(document.IsImported ? DocumentHistoryEventType.Imported : DocumentHistoryEventType.Created, document.CreatedAt, document.AuthorId);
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
                    yield return new HistoryEvent(DocumentHistoryEventType.Approved, entry.OccurredAt, entry.UserId, OnBehalfOf: AbsentOf(entry));
                    break;
                case AuditActions.DocumentAcknowledged:
                    yield return new HistoryEvent(DocumentHistoryEventType.Acknowledged, entry.OccurredAt, entry.UserId, OnBehalfOf: AbsentOf(entry));
                    break;
                case AuditActions.DocumentReassigned:
                    yield return ReplacementOf(entry);
                    break;
                case AuditActions.DocumentArchived:
                    yield return new HistoryEvent(DocumentHistoryEventType.Archived, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentRestored:
                    yield return new HistoryEvent(DocumentHistoryEventType.Restored, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentAnnulmentStarted:
                    yield return new HistoryEvent(DocumentHistoryEventType.AnnulmentStarted, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentAnnulmentDeclined:
                    yield return new HistoryEvent(DocumentHistoryEventType.AnnulmentDeclined, entry.OccurredAt, entry.UserId);
                    break;
                case AuditActions.DocumentAnnulled:
                    yield return new HistoryEvent(DocumentHistoryEventType.Annulled, entry.OccurredAt, entry.UserId);
                    break;
                default:
                    if (Resolutions.TryGetValue(entry.Action, out var ofResolution))
                    {
                        yield return new HistoryEvent(ofResolution, entry.OccurredAt, entry.UserId);
                    }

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
    /// The event of a signature or a seal.
    /// </summary>
    /// <param name="kind">Which of the two it is.</param>
    /// <returns>The kind of the event.</returns>
    private static DocumentHistoryEventType TypeOf(SignatureKind kind) => kind == SignatureKind.Seal ? DocumentHistoryEventType.Sealed : DocumentHistoryEventType.Signed;

    /// <summary>
    /// The signatures made, those that stopped counting too, and the annulments (one event per change that annulled
    /// some).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The events.</returns>
    private static IEnumerable<HistoryEvent> OfSignatures(Document document)
        =>
        [
            .. document.Signatures.Select(static s => new HistoryEvent(TypeOf(s.Kind), s.SignedAt, s.SignerId, OnBehalfOf: s.ActedForUserId)),
            .. document.AnnulledSignatures.Select(static s => new HistoryEvent(TypeOf(s.Kind), s.SignedAt, s.SignerId, OnBehalfOf: s.ActedForUserId)),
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
        => document.Refusals.Select(static r => (UserId: r.RefuserId, Absent: r.ActedForUserId, Moment: r.RefusedAt))
            .Concat(document.InvitedSigners
                .Where(static i => i is { Status: SignerStatus.Rejected, DecidedAt: not null })
                .Select(static i => (UserId: i.Id, Absent: (Guid?)null, Moment: i.DecidedAt!.Value)))
            .Concat(document.Signers
                .Where(static s => s is { Status: SignerStatus.Rejected, DecidedAt: not null })
                .Select(static s => (UserId: s.SubstituteId ?? s.UserId, Absent: s.SubstituteId is null ? (Guid?)null : s.UserId, Moment: s.DecidedAt!.Value)))
            .Distinct()
            .Select(static r => new HistoryEvent(DocumentHistoryEventType.Refused, r.Moment, r.UserId, OnBehalfOf: r.Absent));
}

using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A document with its annexes, which are sent, decided on and archived as one. A document without annexes is a package of
/// one and behaves exactly as by itself. Every document keeps its own route, signatures and refusals; what the package has
/// is worked out from them: its route goes on only when every document has what the stage asks for, so all of them are always
/// in the same state.
/// </summary>
public sealed class DocumentPackage
{
    /// <summary>
    /// The main document, then the annexes in their order.
    /// </summary>
    private readonly List<Document> _documents;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentPackage"/> class.
    /// </summary>
    /// <param name="main">The main document.</param>
    /// <param name="annexes">All of its annexes.</param>
    public DocumentPackage(Document main, IEnumerable<Document> annexes)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(annexes);
        _documents = [main, .. annexes.OrderBy(static a => a.PackageOrder)];
        if (main.IsAnnex || _documents.Skip(1).Any(a => a.PackageId != main.Id) || _documents.Count - 1 != main.AnnexCount)
        {
            // Half a package must never be sent or decided on: the caller loads the whole of it.
            throw new ArgumentException("The documents are not the whole package.", nameof(annexes));
        }
    }

    /// <summary>
    /// Gets the main document.
    /// </summary>
    public Document Main => _documents[0];

    /// <summary>
    /// Gets the annexes in their order.
    /// </summary>
    public IEnumerable<Document> Annexes => _documents.Skip(1);

    /// <summary>
    /// Gets every document, the main one first.
    /// </summary>
    public IReadOnlyList<Document> Documents => _documents;

    /// <summary>
    /// Gets a value indicating whether the package may be deleted: every document of it may.
    /// </summary>
    public bool CanBeDeleted => _documents.TrueForAll(static d => d.CanBeDeleted);

    /// <summary>
    /// Gets a value indicating whether the package may be archived: its main document may, or an annex keeps annulled
    /// signatures, so the package can no longer be deleted.
    /// </summary>
    public bool CanBeArchived => Main is { Status: not (DocumentStatus.InSigning or DocumentStatus.Archived), IsBeingAnnulled: false } && _documents.Exists(static d => d.CanBeArchived);

    /// <summary>
    /// Gets a value indicating whether somebody has signed any document of the package.
    /// </summary>
    public bool HasSignatures => _documents.Exists(static d => d.Signatures.Count > 0);

    /// <summary>
    /// Gets the stage the package is on, or <see langword="null"/> while it is not on its route.
    /// </summary>
    public int? CurrentStage => _documents.Min(static d => d.CurrentStage);

    /// <summary>
    /// Gets the deadline of those the package waits for now.
    /// </summary>
    public DateTimeOffset? CurrentDueAt => _documents.Max(static d => d.CurrentDueAt);

    /// <summary>
    /// Gets the steps addressed to positions and groups which the route of the package has reached and whose people are not
    /// known yet (<see cref="Resolve"/>), each once whatever number of documents waits for it.
    /// </summary>
    internal IReadOnlyList<DocumentRouteAddress> ReachedAddresses
    {
        get
        {
            var stage = CurrentStage;
            var steps = _documents.SelectMany(d => d.UnknownUpTo(stage)).DistinctBy(static a => a.Address).ToList();
            return steps;
        }
    }

    /// <summary>
    /// Determines whether the package waits now for this person to act in this role on any of its documents.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="role">What would be asked of them.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool IsAwaiting(Guid userId, ParticipantRole role) => _documents.Exists(d => d.IsAwaiting(userId, role));

    /// <summary>
    /// Whether every document of the package was last sent at this moment.
    /// </summary>
    /// <param name="moment">The sending a person was shown.</param>
    /// <returns>Whether it was.</returns>
    public bool WasSentAt(DateTimeOffset moment) => _documents.TrueForAll(d => d.SubmittedAt == moment);

    /// <summary>
    /// Whether the package is still what a person was shown: the main document and every annex at these revisions, the same
    /// annexes in the same order.
    /// </summary>
    /// <param name="revision">The revision of the main document.</param>
    /// <param name="annexes">The annexes with their revisions, in the order they were shown.</param>
    /// <returns>Whether nothing changed since.</returns>
    public bool IsAt(int revision, IEnumerable<AnnexRevision> annexes)
        => Main.Revision == revision && Annexes.Select(static a => new AnnexRevision(a.Id, a.Revision)).SequenceEqual(annexes);

    /// <summary>
    /// Sends every document along the route.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    public void Submit(DateTimeOffset moment)
    {
        Each(d => d.Submit(moment));
        Conclude(Main.AuthorId, DocumentProgressStep.Sent, moment);
    }

    /// <summary>
    /// Takes every document back from the route.
    /// </summary>
    /// <param name="userId">Who withdraws the package.</param>
    /// <param name="moment">The current moment.</param>
    public void Withdraw(Guid userId, DateTimeOffset moment)
    {
        Each(d => d.Withdraw(userId, moment));
        if (IsPackage())
        {
            Main.TellOfPackage(Main.AuthorId, DocumentProgressStep.Withdrawn);
        }
    }

    /// <summary>
    /// Moves every document to the archive.
    /// </summary>
    public void Archive()
    {
        if (!IsPackage() || !CanBeArchived)
        {
            // The rule of one document, with its message.
            Main.Archive();
            return;
        }

        _documents.ForEach(static d => d.ArchiveWithPackage());
    }

    /// <summary>
    /// Takes every document back from the archive.
    /// </summary>
    public void Restore()
    {
        if (Main.AnnulsDocumentId is not null)
        {
            throw new DomainException(Texts.T("Акт про анулювання повертають з архіву лише разом із документом, якого він стосується."));
        }

        Each(static d => d.Restore());
    }

    /// <summary>
    /// Ensures that every document may be deleted.
    /// </summary>
    public void EnsureCanBeDeleted() => Each(static d => d.EnsureCanBeDeleted());

    /// <summary>
    /// Gives the annexes the unit, the route and the signature of the main document after it changed.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    public void FollowMain(DateTimeOffset moment)
    {
        foreach (var annex in Annexes)
        {
            Named(annex, a => a.Follow(Main, moment));
        }
    }

    /// <summary>
    /// Gives the annexes the numbers their main document's leads to, by their order: those without one, and those whose
    /// number came from its former one.
    /// </summary>
    /// <param name="former">The former number of the main document, if it had one.</param>
    public void NumberAnnexes(string? former)
    {
        foreach (var annex in Annexes.Where(a => a.RegistrationNumber is not { } number || (former is not null && number.StartsWith($"{former}/", StringComparison.Ordinal))))
        {
            annex.TakeNumber(string.Create(CultureInfo.InvariantCulture, $"{Main.RegistrationNumber}/{annex.PackageOrder}"));
        }
    }

    /// <summary>
    /// Approves every document.
    /// </summary>
    /// <param name="userId">The approver.</param>
    /// <param name="comment">What they add, if anything.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void Approve(Guid userId, string? comment, DateTimeOffset moment, Guid? actedFor = null)
    {
        Each(d => d.Approve(userId, comment, moment, actedFor));
        TellTaskDone(userId, actedFor ?? userId);
        Conclude(userId, DocumentProgressStep.Approved, moment);
    }

    /// <summary>
    /// Confirms that a participant has read every document.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void Acknowledge(Guid userId, DateTimeOffset moment, Guid? actedFor = null)
    {
        Each(d => d.Acknowledge(userId, moment, actedFor));
        TellTaskDone(userId, actedFor ?? userId);
        Conclude(userId, DocumentProgressStep.Acknowledged, moment);
    }

    /// <summary>
    /// Declines to approve the package: every document is refused.
    /// </summary>
    /// <param name="userId">The approver.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void DeclineApproval(Guid userId, string reason, DateTimeOffset moment, Guid? actedFor = null)
    {
        Each(d => d.DeclineApproval(userId, reason, moment, actedFor));
        if (IsPackage())
        {
            TellTaskDone(userId, actedFor ?? userId);
            Main.TellOfPackage(userId, DocumentProgressStep.Refused);
        }
    }

    /// <summary>
    /// Declines to sign the package. A document that is already signed on the person's step keeps the signature, and its
    /// route stops with the others.
    /// </summary>
    /// <param name="userId">The signer.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void Reject(Guid userId, string reason, DateTimeOffset moment, Guid? actedFor = null)
    {
        var step = actedFor ?? userId;
        if (!IsPackage() || !_documents.Exists(d => d.IsAwaitingSignatureFrom(step)))
        {
            Main.Reject(userId, reason, moment, actedFor);
            return;
        }

        var awaited = _documents.ConvertAll(d => (Document: d, Awaited: d.IsAwaitingSignatureFrom(step)));
        foreach (var (document, isAwaited) in awaited)
        {
            if (isAwaited)
            {
                document.Reject(userId, reason, moment, actedFor);
            }
            else
            {
                document.StopWithPackage(moment);
            }
        }

        TellTaskDone(userId, step);
        Main.TellOfPackage(userId, DocumentProgressStep.Refused);
    }

    /// <summary>
    /// Moves the package on after a signature was added to one of its documents. The step is told of once nothing is left
    /// to sign on it, whoever signed: the participant or their substitute.
    /// </summary>
    /// <param name="userId">The signer.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    /// <param name="kind">Whether it was their own signature or the seal of the organization.</param>
    public void AfterSignature(Guid userId, DateTimeOffset moment, Guid? actedFor = null, SignatureKind kind = SignatureKind.Signature)
    {
        if (!IsPackage())
        {
            return;
        }

        // Whoever signs another document of the package at the same moment collides here and decides again.
        Main.Touch(moment);
        Advance(moment);
        var step = actedFor ?? userId;
        if (!IsPending(step))
        {
            TellTaskDone(userId, step);
            Main.TellOfPackage(userId, kind == SignatureKind.Seal ? DocumentProgressStep.Sealed : DocumentProgressStep.Signed);
        }
    }

    /// <summary>
    /// Gives everybody the package waits for now another deadline.
    /// </summary>
    /// <param name="day">The last day (in Kyiv time) they may act on.</param>
    /// <param name="reason">Why it is moved.</param>
    /// <param name="userId">Who moves it.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>The records of the change, for the caller to keep.</returns>
    public IReadOnlyList<DocumentDeadlineChange> MoveDeadline(DateOnly day, string reason, Guid userId, DateTimeOffset moment)
    {
        if (!IsPackage() || CurrentStage is not { } stage)
        {
            return [Main.MoveDeadline(day, reason, userId, moment)];
        }

        var previous = CurrentDueAt;
        var changes = _documents.Where(static d => d.CurrentStage is not null).Select(d => d.MoveDeadline(day, reason, userId, moment)).ToList();
        var ofMain = changes.Find(c => c.DocumentId == Main.Id);
        if (ofMain is null)
        {
            // Everybody acted on the main document already: its history still tells of the new deadline.
            ofMain = Main.NoteDeadline(stage, previous, day, reason, userId, moment);
            changes.Add(ofMain);
        }

        Main.TellOfDeadline(ofMain);
        return changes;
    }

    /// <summary>
    /// Annuls every document: the parties signed all of them as one.
    /// </summary>
    /// <param name="actorId">Who signed the act last, or <see langword="null"/> for a person without an account.</param>
    /// <param name="moment">When.</param>
    internal void BecomeAnnulled(Guid? actorId, DateTimeOffset moment)
    {
        _documents.ForEach(d => d.BecomeAnnulled(moment));
        Main.TellOfAnnulment(actorId);
    }

    /// <summary>
    /// Leaves on the route of every document the stages whose conditions the main one meets, right before the package is sent.
    /// </summary>
    /// <param name="decision">The decision on the whole route of the main document.</param>
    /// <param name="moment">The current moment.</param>
    internal void Decide(RouteDecision decision, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (decision.Conditional.Count == 0)
        {
            return;
        }

        Main.Annul(Main.Decide(decision, moment), Main.File, AnnulmentReason.RouteChanged, moment);
        FollowMain(moment);
    }

    /// <summary>
    /// Whether a person's step is decided on every document of the package, or the package is not on its route any more.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <returns><see langword="true"/> when nothing is left to do on it.</returns>
    internal bool IsDecided(Guid userId) => Main.Status != DocumentStatus.InSigning || !IsPending(userId);

    /// <summary>
    /// Puts on the routes of the documents the people a reached step addressed to a position or a group leads to, on all of
    /// them or on none, and moves the package on.
    /// </summary>
    /// <param name="step">The step (of one of <see cref="ReachedAddresses"/>).</param>
    /// <param name="people">Who holds the position or belongs to the group, and may act in the role.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns><see langword="false"/> when nobody can act on the step: the route goes on waiting for it.</returns>
    internal bool Resolve(RouteAddress step, IReadOnlyCollection<Guid> people, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(people);
        var stage = CurrentStage;
        var waiting = _documents
            .SelectMany(d => d.UnknownUpTo(stage).Where(a => a.Address == step).Select(a => (Document: d, Address: a)))
            .ToList();
        if (waiting.Count == 0)
        {
            throw new InvalidOperationException("The route has not reached this step, or its people are known.");
        }

        if (!waiting.TrueForAll(w => w.Document.CanFill(w.Address, people)))
        {
            return false;
        }

        var added = waiting.SelectMany(w => w.Document.Fill(w.Address, people, moment)).Distinct().ToList();
        _documents.ForEach(d => d.Cover(step, added, people, moment));
        Advance(moment);
        return true;
    }

    /// <summary>
    /// Tells the author and those who manage documents that nobody can act on a reached step, once until somebody can.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="moment">The current moment.</param>
    internal void ReportUnfilled(RouteAddress step, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (_documents.FindAll(d => d.MarkUnfilled(step, moment)).Count > 0)
        {
            Main.TellOfUnfilled(step.Name);
        }
    }

    /// <summary>
    /// Whether a person has already signed some document of the package while another one still waits for them: their step
    /// can no longer be given to anybody else as a whole.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <returns><see langword="true"/> when they have.</returns>
    internal bool IsPartlyDecided(Guid userId)
        => IsPending(userId)
            && _documents.Exists(d => d.Signers.Any(s => s.UserId == userId && s.Status is not (SignerStatus.Pending or SignerStatus.Superseded)));

    /// <summary>
    /// Whether somebody is signing one of the documents at this moment.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <returns><see langword="true"/> while a signing turn lasts.</returns>
    internal bool IsBeingSigned(DateTimeOffset moment) => _documents.Exists(d => d.SigningTurnUserId is not null && d.SigningTurnExpiresAt > moment);

    /// <summary>
    /// Whether a person's undecided step may be given to another one now, on every document of the package. The parties of an
    /// act of annulment are those of the document it is about: nobody else agrees in their place.
    /// </summary>
    /// <param name="fromId">The person asked now.</param>
    /// <param name="toId">The person to ask instead.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns><see langword="false"/> when nothing is awaited of the first or they have signed a part of the package, the
    /// second is on the route already, or somebody is signing at this moment.</returns>
    internal bool CanReassign(Guid fromId, Guid toId, DateTimeOffset moment)
        => Main is { Status: DocumentStatus.InSigning, IsAnnulmentAct: false }
            && fromId != toId
            && _documents.Exists(d => d.Signers.Any(s => s.UserId == fromId && s.Status == SignerStatus.Pending && RouteRules.IsBlocking(s.Role)))
            && !IsPartlyDecided(fromId)
            && !_documents.Exists(d => d.Signers.Any(s => s.UserId == toId))
            && !IsBeingSigned(moment);

    /// <summary>
    /// Gives a person's undecided step to another one on every document. The stage, the role and the deadline stay, and
    /// nobody who decided already is touched.
    /// </summary>
    /// <param name="fromId">The person asked now.</param>
    /// <param name="toId">The person asked from now on.</param>
    /// <param name="userId">Who replaces them.</param>
    /// <param name="moment">The current moment.</param>
    internal void Reassign(Guid fromId, Guid toId, Guid userId, DateTimeOffset moment)
    {
        if (!CanReassign(fromId, toId, moment))
        {
            throw new DomainException(Texts.T("Цього учасника зараз не можна замінити в маршруті документа."));
        }

        foreach (var document in _documents.Where(d => d.Signers.Any(s => s.UserId == fromId)))
        {
            document.HandOver(fromId, toId, moment);
        }

        Main.Touch(moment);
        Main.AnnounceHandover(userId);
    }

    /// <summary>
    /// Changes an annex; a refusal names it.
    /// </summary>
    /// <param name="annex">The annex.</param>
    /// <param name="change">The change.</param>
    private static void Named(Document annex, Action<Document> change)
    {
        try
        {
            change(annex);
        }
        catch (DomainException exception)
        {
            throw new DomainException(Texts.T("Додаток «{0}»: {1}", annex.Title, exception.Message), exception);
        }
    }

    /// <summary>
    /// Whether there are annexes.
    /// </summary>
    /// <returns>Whether there are.</returns>
    private bool IsPackage() => _documents.Count > 1;

    /// <summary>
    /// Whether any document still waits, or will wait, for a person.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <returns><see langword="true"/> when their step is undecided somewhere.</returns>
    private bool IsPending(Guid userId)
        => _documents.Exists(d => d.Signers.Any(s => s.UserId == userId && s.Status == SignerStatus.Pending) || d.FindInvited(userId) is { Status: SignerStatus.Pending });

    /// <summary>
    /// Tells whoever a step was asked of that somebody else did it, once for the whole package. A document of its own tells
    /// them by itself.
    /// </summary>
    /// <param name="actorId">Who acted.</param>
    /// <param name="stepUserId">The participant whose step it was.</param>
    private void TellTaskDone(Guid actorId, Guid stepUserId)
    {
        if (!IsPackage())
        {
            return;
        }

        Main.AnnounceTaskDone(actorId, [.. _documents.SelectMany(d => d.AskedWith(stepUserId)).Distinct()]);
    }

    /// <summary>
    /// Moves the package on after a step on all of its documents, and tells of the step once.
    /// </summary>
    /// <param name="userId">Who made it.</param>
    /// <param name="step">The step.</param>
    /// <param name="moment">The current moment.</param>
    private void Conclude(Guid userId, DocumentProgressStep step, DateTimeOffset moment)
    {
        if (IsPackage())
        {
            Advance(moment);
            Main.TellOfPackage(userId, step);
        }
    }

    /// <summary>
    /// Moves every document to the first stage any of them still waits on: the next one opens on all of them at once, and
    /// they end together.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    private void Advance(DateTimeOffset moment)
    {
        var stage = _documents.Min(static d => d.OwnStage());
        _documents.ForEach(d => d.MoveWithPackage(stage, moment));
    }

    /// <summary>
    /// Does the same to every document; a refusal names the annex it is about.
    /// </summary>
    /// <param name="change">The change.</param>
    private void Each(Action<Document> change)
    {
        change(Main);
        foreach (var annex in Annexes)
        {
            Named(annex, change);
        }
    }
}

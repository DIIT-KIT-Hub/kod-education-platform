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
    public bool CanBeArchived => Main.Status is not (DocumentStatus.InSigning or DocumentStatus.Archived) && _documents.Exists(static d => d.CanBeArchived);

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
    public void Restore() => Each(static d => d.Restore());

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
    /// Approves every document.
    /// </summary>
    /// <param name="userId">The approver.</param>
    /// <param name="comment">What they add, if anything.</param>
    /// <param name="moment">The current moment.</param>
    public void Approve(Guid userId, string? comment, DateTimeOffset moment)
    {
        Each(d => d.Approve(userId, comment, moment));
        Conclude(userId, DocumentProgressStep.Approved, moment);
    }

    /// <summary>
    /// Confirms that a participant has read every document.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <param name="moment">The current moment.</param>
    public void Acknowledge(Guid userId, DateTimeOffset moment)
    {
        Each(d => d.Acknowledge(userId, moment));
        Conclude(userId, DocumentProgressStep.Acknowledged, moment);
    }

    /// <summary>
    /// Declines to approve the package: every document is refused.
    /// </summary>
    /// <param name="userId">The approver.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The current moment.</param>
    public void DeclineApproval(Guid userId, string reason, DateTimeOffset moment)
    {
        Each(d => d.DeclineApproval(userId, reason, moment));
        if (IsPackage())
        {
            Main.TellOfPackage(userId, DocumentProgressStep.Refused);
        }
    }

    /// <summary>
    /// Declines to sign the package. A document the person has already signed keeps the signature, and its route stops with
    /// the others.
    /// </summary>
    /// <param name="userId">The signer.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The current moment.</param>
    public void Reject(Guid userId, string reason, DateTimeOffset moment)
    {
        if (!IsPackage() || !IsAwaiting(userId, ParticipantRole.Sign))
        {
            Main.Reject(userId, reason, moment);
            return;
        }

        var awaited = _documents.ConvertAll(d => (Document: d, Awaited: d.IsAwaitingSignatureFrom(userId)));
        foreach (var (document, isAwaited) in awaited)
        {
            if (isAwaited)
            {
                document.Reject(userId, reason, moment);
            }
            else
            {
                document.StopWithPackage(moment);
            }
        }

        Main.TellOfPackage(userId, DocumentProgressStep.Refused);
    }

    /// <summary>
    /// Moves the package on after a signature was added to one of its documents. The step is told of once the person has
    /// signed all of them.
    /// </summary>
    /// <param name="userId">The signer.</param>
    /// <param name="moment">The current moment.</param>
    public void AfterSignature(Guid userId, DateTimeOffset moment)
    {
        if (!IsPackage())
        {
            return;
        }

        // Whoever signs another document of the package at the same moment collides here and decides again.
        Main.Touch(moment);
        Advance(moment);
        if (_documents.TrueForAll(d => !d.Signers.Any(s => s.UserId == userId && s.Status == SignerStatus.Pending)))
        {
            Main.TellOfPackage(userId, DocumentProgressStep.Signed);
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

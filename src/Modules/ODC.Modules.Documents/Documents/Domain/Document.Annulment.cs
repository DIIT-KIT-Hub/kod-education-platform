using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// The annulment of a completed document by agreement of its parties: an act, a document of its own, which everybody whose
/// signature or approval stands on the document signs or approves. The document and the act keep all of their signatures.
/// It is no annulment of a signature (<see cref="Annul"/>), which stops counting because the document changed.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// The maximum length of the reason of an annulment.
    /// </summary>
    public const int AnnulmentGroundsMaxLength = 2000;

    /// <summary>
    /// Gets the act that annuls the document: the one its parties are deciding on, or the one they agreed to. An annex is
    /// annulled with its main document, which names the act.
    /// </summary>
    public Guid? AnnulmentActId { get; private set; }

    /// <summary>
    /// Gets since when the document is annulled: the moment the last party signed the act.
    /// </summary>
    public DateTimeOffset? AnnulledAt { get; private set; }

    /// <summary>
    /// Gets the document this one is an act of annulment of; <see langword="null"/> once that document was destroyed with its
    /// case: the act stays one (<see cref="IsAnnulmentAct"/>) and goes to the archive by itself from then on.
    /// </summary>
    public Guid? AnnulsDocumentId { get; private set; }

    /// <summary>
    /// Gets why the act annuls its document.
    /// </summary>
    [AuditMask]
    public string? AnnulmentGrounds { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the document is an act of annulment: it goes along its route once, as it was made.
    /// </summary>
    public bool IsAnnulmentAct => AnnulmentGrounds is not null;

    /// <summary>
    /// Gets a value indicating whether the parties are deciding on an act that annuls the document. It is in force until the
    /// last of them agrees.
    /// </summary>
    public bool IsBeingAnnulled => AnnulmentActId is not null && AnnulledAt is null;

    /// <summary>
    /// Gets a value indicating whether an annulment of the document may begin: its route came to its end here, and it annuls
    /// nothing itself.
    /// </summary>
    public bool MayBeAnnulled => Status is DocumentStatus.Signed or DocumentStatus.Approved && !IsImported && !IsAnnex && !IsAnnulmentAct && !IsBeingAnnulled;

    /// <summary>
    /// Finds the parties of a completed document: everybody whose signature stands on it, those without an account too, or of a
    /// document nobody signed everybody who approved it. A person of the route whose substitute acted is the party, and
    /// whoever only acknowledged the document or was told of it agreed to nothing.
    /// </summary>
    /// <returns>The parties as the participants of a route, in the order of this one; none when nobody can agree.</returns>
    internal IReadOnlyList<RouteParticipant> FindParties()
    {
        var role = Status == DocumentStatus.Signed ? ParticipantRole.Sign : ParticipantRole.Approve;
        var decided = role == ParticipantRole.Sign ? SignerStatus.Signed : SignerStatus.Approved;
        var parties = _signers
            .Where(s => s.Role == role && s.Status == decided)
            .Select(static s => (s.Order, Party: new RouteParticipant(s.UserId, s.Role)))
            .Concat(_invited
                .Where(i => role == ParticipantRole.Sign && i.Status == decided)
                .Select(static i => (i.Order, Party: new RouteParticipant(Guid.Empty, ParticipantRole.Sign, Invitee: i.Invitee))))
            .OrderBy(static p => p.Order)
            .Select(static p => p.Party)
            .ToList();
        return parties;
    }

    /// <summary>
    /// Makes a new document the act that annuls another one.
    /// </summary>
    /// <param name="original">The document it annuls.</param>
    /// <param name="grounds">Why.</param>
    internal void MakeAnnulmentOf(Document original, string grounds)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (Status != DocumentStatus.Draft)
        {
            throw new InvalidOperationException("An act is made before it is sent.");
        }

        AnnulsDocumentId = original.Id;
        AnnulmentGrounds = Guard.Text(grounds, AnnulmentGroundsMaxLength, "Причина анулювання");
    }

    /// <summary>
    /// Begins the annulment: the parties have the act.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="moment">The current moment.</param>
    internal void BeginAnnulment(Guid actId, DateTimeOffset moment)
    {
        if (!MayBeAnnulled)
        {
            throw new DomainException(Texts.T("Анулювати можна лише підписаний або погоджений документ."));
        }

        AnnulmentActId = actId;
        UpdatedAt = moment;
    }

    /// <summary>
    /// Ends the annulment without its end: a party refused, or the act was withdrawn. The document stays in force.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void EndAnnulment(DateTimeOffset moment)
    {
        if (!IsBeingAnnulled)
        {
            throw new InvalidOperationException("No annulment of the document is under way.");
        }

        AnnulmentActId = null;
        UpdatedAt = moment;
    }

    /// <summary>
    /// Annuls the document; an annex goes with its main document.
    /// </summary>
    /// <param name="moment">When the last party agreed.</param>
    internal void BecomeAnnulled(DateTimeOffset moment)
    {
        if (Status is not (DocumentStatus.Signed or DocumentStatus.Approved) || (!IsAnnex && !IsBeingAnnulled))
        {
            throw new InvalidOperationException("Only a completed document whose parties agreed is annulled.");
        }

        Status = DocumentStatus.Annulled;
        AnnulledAt = moment;
        UpdatedAt = moment;
    }

    /// <summary>
    /// Tells other modules that the document is annulled, once for its whole package.
    /// </summary>
    /// <param name="actorId">Who signed last.</param>
    internal void TellOfAnnulment(Guid? actorId)
    {
        if (AnnulmentActId is { } act)
        {
            Raise(new DocumentAnnulled(Id, act, actorId));
        }
    }

    /// <summary>
    /// Ends the route of an act its author takes back: unlike a draft it is not corrected, so it ends like a refused one and
    /// keeps the signatures it has.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    private void WithdrawAct(DateTimeOffset moment)
    {
        Halt(moment);
        Tell(AuthorId, DocumentProgressStep.Withdrawn);
    }
}

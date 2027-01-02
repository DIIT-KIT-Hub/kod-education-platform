using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A step of a document's route asked of a person without an account (<see cref="Invitee"/>). They only sign: no account,
/// profile or membership is made for them, and the row's identifier stands for them wherever a participant is named by
/// one (the signing turn, the signature, the events).
/// </summary>
public sealed class InvitedSigner : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="InvitedSigner"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="step">The step with the person asked.</param>
    internal InvitedSigner(Guid documentId, RouteStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        var invitee = step.Invitee ?? throw new ArgumentException("The step is not asked of an invited person.", nameof(step));
        DocumentId = documentId;
        Name = invitee.Name;
        Email = invitee.Email;
        TaxNumber = invitee.TaxNumber;
        Edrpou = invitee.Edrpou;
        EuropeanIdentifier = invitee.EuropeanIdentifier;
        MoveTo(step);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="InvitedSigner"/> class for EF Core materialization.
    /// </summary>
    private InvitedSigner()
    {
        Name = string.Empty;
        Email = string.Empty;
    }

    /// <summary>
    /// Gets the document identifier.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets what the author calls the person.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the address the invitation goes to.
    /// </summary>
    [AuditMask]
    public string Email { get; private set; }

    /// <summary>
    /// Gets the taxpayer number the certificate of their key must carry, if the author named one.
    /// </summary>
    [AuditMask]
    public string? TaxNumber { get; private set; }

    /// <summary>
    /// Gets the organization's code the certificate of their key must carry, if the author named one.
    /// </summary>
    public string? Edrpou { get; private set; }

    /// <summary>
    /// Gets the identifier the certificate of their key must carry when it was issued in the EU (<see cref="Domain.EuropeanIdentifier"/>):
    /// they sign in a program of their own, and neither number above is named.
    /// </summary>
    [AuditMask]
    public string? EuropeanIdentifier { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the person signs with a key issued in the EU, in a program of their own.
    /// </summary>
    public bool IsEuropean => EuropeanIdentifier is not null;

    /// <summary>
    /// Gets the 1-based stage.
    /// </summary>
    public int Stage { get; private set; }

    /// <summary>
    /// Gets the 1-based position on the route.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets the limit of the stage in calendar days, if it has one.
    /// </summary>
    public int? DaysLimit { get; private set; }

    /// <summary>
    /// Gets the decision state.
    /// </summary>
    public SignerStatus Status { get; private set; }

    /// <summary>
    /// Gets the moment of the decision.
    /// </summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>
    /// Gets the reason of a refusal.
    /// </summary>
    [AuditMask]
    public string? Comment { get; private set; }

    /// <summary>
    /// Gets since when the document waits for the person: the moment their stage opened.
    /// </summary>
    public DateTimeOffset? WaitingSince { get; private set; }

    /// <summary>
    /// Gets the moment they should sign by.
    /// </summary>
    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>
    /// Gets the person as the author named them.
    /// </summary>
    internal Invitee Invitee => new(Name, Email, TaxNumber, Edrpou, EuropeanIdentifier);

    /// <summary>
    /// Gives the person another place on the route.
    /// </summary>
    /// <param name="step">The place.</param>
    internal void MoveTo(RouteStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        Stage = step.Stage;
        Order = step.Order;
        DaysLimit = step.DaysLimit;
    }

    /// <summary>
    /// Begins to wait for the person, whose stage has opened.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void Open(DateTimeOffset moment)
    {
        WaitingSince = moment;
        DueAt = DaysLimit is { } days ? DeadlineRules.After(moment, days) : null;
    }

    /// <summary>
    /// Gives the person another deadline.
    /// </summary>
    /// <param name="dueAt">The moment they should sign by.</param>
    internal void MoveDeadline(DateTimeOffset dueAt) => DueAt = dueAt;

    /// <summary>
    /// Stops waiting for the person (the route stopped before they acted).
    /// </summary>
    internal void Close()
    {
        WaitingSince = null;
        DueAt = null;
    }

    /// <summary>
    /// Marks the step as signed.
    /// </summary>
    /// <param name="moment">The decision moment.</param>
    internal void MarkSigned(DateTimeOffset moment)
    {
        Status = SignerStatus.Signed;
        DecidedAt = moment;
    }

    /// <summary>
    /// Marks the step as rejected.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The decision moment.</param>
    internal void MarkRejected(string reason, DateTimeOffset moment)
    {
        // Validate before changing any state.
        Comment = Guard.Text(reason, DocumentSigner.CommentMaxLength, "Причина відмови");
        Status = SignerStatus.Rejected;
        DecidedAt = moment;
    }

    /// <summary>
    /// Resets the step to the pending state (a document withdrawn or sent again).
    /// </summary>
    internal void Reset()
    {
        Status = SignerStatus.Pending;
        DecidedAt = null;
        Comment = null;
        Close();
    }
}

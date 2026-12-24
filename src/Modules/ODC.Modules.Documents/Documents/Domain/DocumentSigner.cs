using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A step of a document's route: a participant and what the route asks of them (<see cref="ParticipantRole"/>). The name is
/// that of the first role a route had; a row is any participant.
/// </summary>
public sealed class DocumentSigner : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Comment"/>.
    /// </summary>
    public const int CommentMaxLength = 1000;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentSigner"/> class.
    /// </summary>
    /// <param name="documentId">The document identifier.</param>
    /// <param name="step">The person, their role and their place on the route.</param>
    /// <param name="admittedAt">When the author put the participant on the route.</param>
    internal DocumentSigner(Guid documentId, RouteStep step, DateTimeOffset admittedAt)
    {
        ArgumentNullException.ThrowIfNull(step);
        DocumentId = documentId;
        UserId = step.UserId;
        Role = step.Role;
        Stage = step.Stage;
        Order = step.Order;
        DaysLimit = step.DaysLimit;
        AdmittedAt = admittedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentSigner"/> class for EF Core materialization.
    /// </summary>
    private DocumentSigner()
    {
    }

    /// <summary>
    /// Gets the document identifier.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the participant's user identifier.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the participant.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets what the route asks of the participant.
    /// </summary>
    public ParticipantRole Role { get; private set; }

    /// <summary>
    /// Gets the 1-based stage: the participants of one stage act in parallel, the next one opens when all of them did.
    /// </summary>
    public int Stage { get; private set; }

    /// <summary>
    /// Gets the 1-based position on the whole route (stage by stage).
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets when the author put the participant on the route (saving a route that already names them keeps it: only taking
    /// them off and putting them on again admits them anew, review R2-Q02). A person who no longer works in the
    /// organization sees the document as a guest only when this is later than their departure
    /// (<see cref="Member.LeftAt"/>): what they were put on as a member, or as a guest before they were hired, stays
    /// behind when they leave (review R2-T01).
    /// </summary>
    public DateTimeOffset AdmittedAt { get; private set; }

    /// <summary>
    /// Gets the decision state.
    /// </summary>
    public SignerStatus Status { get; private set; }

    /// <summary>
    /// Gets the moment of the decision (of someone who is only told of the document: when they were).
    /// </summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>
    /// Gets the participant's comment (mandatory when rejecting).
    /// </summary>
    [AuditMask]
    public string? Comment { get; private set; }

    /// <summary>
    /// Gets how many calendar days the participants of the stage have from the moment it opens, if it has a deadline (the
    /// rows of one stage hold the same number).
    /// </summary>
    public int? DaysLimit { get; private set; }

    /// <summary>
    /// Gets since when the document waits for the participant: the moment their stage opened. It stays once they acted.
    /// </summary>
    public DateTimeOffset? WaitingSince { get; private set; }

    /// <summary>
    /// Gets the moment the participant should act by: the end of a day in Kyiv time. Only a pending step of the document's
    /// current stage is waited for, so a deadline never decides anything by itself.
    /// </summary>
    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>
    /// Begins to wait for the participant, whose stage has opened: from now on the days of its limit run.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void Open(DateTimeOffset moment)
    {
        WaitingSince = moment;
        DueAt = DaysLimit is { } days ? DeadlineRules.After(moment, days) : null;
    }

    /// <summary>
    /// Gives the participant another deadline.
    /// </summary>
    /// <param name="dueAt">The moment they should act by.</param>
    internal void MoveDeadline(DateTimeOffset dueAt) => DueAt = dueAt;

    /// <summary>
    /// Stops waiting for the participant (the route stopped before they acted).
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
    /// Marks the step as approved.
    /// </summary>
    /// <param name="comment">What the approver adds, if anything.</param>
    /// <param name="moment">The decision moment.</param>
    internal void MarkApproved(string? comment, DateTimeOffset moment)
    {
        Comment = Guard.OptionalText(comment, CommentMaxLength, "Коментар");
        Status = SignerStatus.Approved;
        DecidedAt = moment;
    }

    /// <summary>
    /// Marks the document as read by the participant.
    /// </summary>
    /// <param name="moment">The moment of the confirmation.</param>
    internal void MarkAcknowledged(DateTimeOffset moment)
    {
        Status = SignerStatus.Acknowledged;
        DecidedAt = moment;
    }

    /// <summary>
    /// Marks that the document reached a participant who is only told of it.
    /// </summary>
    /// <param name="moment">When their stage opened.</param>
    internal void MarkInformed(DateTimeOffset moment)
    {
        Status = SignerStatus.Informed;
        DecidedAt = moment;
    }

    /// <summary>
    /// Marks the step as rejected.
    /// </summary>
    /// <param name="reason">The reason of the rejection.</param>
    /// <param name="moment">The decision moment.</param>
    internal void MarkRejected(string reason, DateTimeOffset moment)
    {
        // Validate before changing any state.
        Comment = Guard.Text(reason, CommentMaxLength, "Причина відмови");
        Status = SignerStatus.Rejected;
        DecidedAt = moment;
    }

    /// <summary>
    /// Resets the step to the pending state (used when a document is withdrawn or sent again).
    /// </summary>
    internal void Reset()
    {
        Status = SignerStatus.Pending;
        DecidedAt = null;
        Comment = null;
        Close();
    }
}

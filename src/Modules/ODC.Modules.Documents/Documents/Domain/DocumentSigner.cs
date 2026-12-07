using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A step of a document's signing route: a user who has to sign the document.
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
    /// <param name="userId">The signer's user identifier.</param>
    /// <param name="order">The 1-based position in the route.</param>
    /// <param name="admittedAt">When the author put the signer on the route.</param>
    internal DocumentSigner(Guid documentId, Guid userId, int order, DateTimeOffset admittedAt)
    {
        DocumentId = documentId;
        UserId = userId;
        Order = order;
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
    /// Gets the signer's user identifier.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the signer.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the 1-based position in the route.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets when the author last put the signer on the route (saving the route again confirms it). A person who no
    /// longer works in the organization sees the document as a guest only when this is later than their departure
    /// (<see cref="Member.LeftAt"/>): what they were put on as a member, or as a guest before they were hired, stays
    /// behind when they leave (review R2-T01).
    /// </summary>
    public DateTimeOffset AdmittedAt { get; private set; }

    /// <summary>
    /// Gets the decision state.
    /// </summary>
    public SignerStatus Status { get; private set; }

    /// <summary>
    /// Gets the moment of the decision.
    /// </summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>
    /// Gets the signer's comment (mandatory when rejecting).
    /// </summary>
    [AuditMask]
    public string? Comment { get; private set; }

    /// <summary>
    /// Records that the author put the signer on the route again.
    /// </summary>
    /// <param name="moment">When.</param>
    internal void Admit(DateTimeOffset moment) => AdmittedAt = moment;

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
    /// Resets the step to the pending state (used when a rejected document is resubmitted).
    /// </summary>
    internal void Reset()
    {
        Status = SignerStatus.Pending;
        DecidedAt = null;
        Comment = null;
    }
}

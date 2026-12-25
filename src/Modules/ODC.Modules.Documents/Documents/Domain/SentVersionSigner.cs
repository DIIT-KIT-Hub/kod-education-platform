using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A step of the route of a <see cref="SentVersion"/>, with the decision it held when the document came back.
/// </summary>
public sealed class SentVersionSigner : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionSigner"/> class.
    /// </summary>
    /// <param name="sentVersionId">The sent version.</param>
    /// <param name="signer">The step of the document's route.</param>
    /// <param name="addressName">The position or the group the step was addressed to, if any.</param>
    internal SentVersionSigner(Guid sentVersionId, DocumentSigner signer, string? addressName)
    {
        SentVersionId = sentVersionId;
        UserId = signer.UserId;
        Role = signer.Role;
        Stage = signer.Stage;
        Order = signer.Order;
        Status = signer.Status;
        DecidedAt = signer.DecidedAt;
        Comment = signer.Comment;
        DaysLimit = signer.DaysLimit;
        ActedById = signer.ActedById;
        AddressName = addressName;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionSigner"/> class for EF Core materialization.
    /// </summary>
    private SentVersionSigner()
    {
    }

    /// <summary>
    /// Gets the identifier of the sent version.
    /// </summary>
    public Guid SentVersionId { get; private set; }

    /// <summary>
    /// Gets the participant's user identifier.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the participant.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets what the route asked of the participant.
    /// </summary>
    public ParticipantRole Role { get; private set; }

    /// <summary>
    /// Gets the 1-based stage.
    /// </summary>
    public int Stage { get; private set; }

    /// <summary>
    /// Gets the 1-based position in the route.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets the decision state.
    /// </summary>
    public SignerStatus Status { get; private set; }

    /// <summary>
    /// Gets the moment of the decision.
    /// </summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>
    /// Gets the participant's comment (the reason of a refusal).
    /// </summary>
    [AuditMask]
    public string? Comment { get; private set; }

    /// <summary>
    /// Gets how many calendar days the stage had, if it had a deadline.
    /// </summary>
    public int? DaysLimit { get; private set; }

    /// <summary>
    /// Gets who acted when it was not the participant (<see cref="DocumentSigner.ActedById"/>).
    /// </summary>
    public Guid? ActedById { get; private set; }

    /// <summary>
    /// Gets the person of <see cref="ActedById"/>.
    /// </summary>
    public Member? ActedBy { get; private set; }

    /// <summary>
    /// Gets the position or the group the step was addressed to, if any.
    /// </summary>
    public string? AddressName { get; private set; }
}

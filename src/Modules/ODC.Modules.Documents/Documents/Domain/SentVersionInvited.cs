using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A person without an account on the route of a <see cref="SentVersion"/>, with the decision they had made when the
/// document came back. Their address and numbers are not kept twice.
/// </summary>
public sealed class SentVersionInvited : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionInvited"/> class.
    /// </summary>
    /// <param name="sentVersionId">The sent version.</param>
    /// <param name="signer">The step of the document's route.</param>
    internal SentVersionInvited(Guid sentVersionId, InvitedSigner signer)
    {
        ArgumentNullException.ThrowIfNull(signer);
        SentVersionId = sentVersionId;
        InvitedSignerId = signer.Id;
        Name = signer.Name;
        Stage = signer.Stage;
        Order = signer.Order;
        DaysLimit = signer.DaysLimit;
        Status = signer.Status;
        DecidedAt = signer.DecidedAt;
        Comment = signer.Comment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionInvited"/> class for EF Core materialization.
    /// </summary>
    private SentVersionInvited()
    {
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the identifier of the sent version.
    /// </summary>
    public Guid SentVersionId { get; private set; }

    /// <summary>
    /// Gets the step of the route it is a copy of. No foreign key: the author may take the person off the route meanwhile.
    /// </summary>
    public Guid InvitedSignerId { get; private set; }

    /// <summary>
    /// Gets what the author called the person.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the 1-based stage.
    /// </summary>
    public int Stage { get; private set; }

    /// <summary>
    /// Gets the 1-based position in the route.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets how many calendar days the stage had, if it had a deadline.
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
}

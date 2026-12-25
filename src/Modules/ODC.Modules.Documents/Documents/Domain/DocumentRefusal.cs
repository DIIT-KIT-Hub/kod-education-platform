using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A refusal to sign or approve that no longer stands on the route: the author took the person off it or sent the document again. It
/// is kept beside the annulled signatures, so a document signed by the others still shows that someone refused (audit
/// OBJ-10).
/// </summary>
public sealed class DocumentRefusal : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRefusal"/> class.
    /// </summary>
    /// <param name="signer">The step of the route that holds the refusal.</param>
    internal DocumentRefusal(DocumentSigner signer)
    {
        DocumentId = signer.DocumentId;
        UserId = signer.SubstituteId ?? signer.UserId;
        ActedForUserId = signer.SubstituteId is null ? null : signer.UserId;
        Reason = signer.Comment ?? string.Empty;
        RefusedAt = signer.DecidedAt!.Value;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRefusal"/> class for a person without an account.
    /// </summary>
    /// <param name="signer">The step of the route that holds the refusal.</param>
    internal DocumentRefusal(InvitedSigner signer)
    {
        DocumentId = signer.DocumentId;
        InvitedSignerId = signer.Id;
        InvitedName = signer.Name;
        Reason = signer.Comment ?? string.Empty;
        RefusedAt = signer.DecidedAt!.Value;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRefusal"/> class for EF Core.
    /// </summary>
    private DocumentRefusal()
    {
        Reason = null!;
    }

    /// <summary>
    /// Gets the document identifier.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets who refused; <see langword="null"/> for a person without an account.
    /// </summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Gets the step of the person without an account who refused. No foreign key: the refusal outlives the step.
    /// </summary>
    public Guid? InvitedSignerId { get; private set; }

    /// <summary>
    /// Gets what the author called the person without an account.
    /// </summary>
    public string? InvitedName { get; private set; }

    /// <summary>
    /// Gets who refused: the user, or the step of the person without an account.
    /// </summary>
    public Guid RefuserId => UserId ?? InvitedSignerId ?? Guid.Empty;

    /// <summary>
    /// Gets the name of whoever refused (of a user, when <see cref="User"/> is loaded).
    /// </summary>
    public string RefuserName => InvitedName ?? User?.FullName ?? string.Empty;

    /// <summary>
    /// Gets the person who refused.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the participant in whose place they refused as a substitute, if they did.
    /// </summary>
    public Guid? ActedForUserId { get; private set; }

    /// <summary>
    /// Gets the person of <see cref="ActedForUserId"/>.
    /// </summary>
    public Member? ActedForUser { get; private set; }

    /// <summary>
    /// Gets the reason they gave.
    /// </summary>
    [AuditMask]
    public string Reason { get; private set; }

    /// <summary>
    /// Gets the moment of the refusal.
    /// </summary>
    public DateTimeOffset RefusedAt { get; private set; }

    /// <summary>
    /// Gets the participant whose step of the route was refused.
    /// </summary>
    internal Guid StepUserId => ActedForUserId ?? RefuserId;
}

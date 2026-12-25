using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// A prohibition to destroy a case or one document (a court case, an inspection): while it stands, no act may include the
/// case, whatever its retention period.
/// </summary>
public sealed class LegalHold : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Reason"/>.
    /// </summary>
    public const int ReasonMaxLength = 1000;

    /// <summary>
    /// Initializes a new instance of the <see cref="LegalHold"/> class.
    /// </summary>
    /// <param name="caseFileId">The case, or <see langword="null"/> for a hold on a document.</param>
    /// <param name="documentId">The document, or <see langword="null"/> for a hold on a case.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="userId">Who places it.</param>
    /// <param name="moment">The current moment.</param>
    public LegalHold(Guid? caseFileId, Guid? documentId, string reason, Guid userId, DateTimeOffset moment)
    {
        if (caseFileId is null == documentId is null)
        {
            throw new ArgumentException("A hold is on a case or on a document.", nameof(documentId));
        }

        CaseFileId = caseFileId;
        DocumentId = documentId;
        Reason = Guard.Text(reason, ReasonMaxLength, "Причина");
        PlacedById = userId;
        PlacedAt = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LegalHold"/> class for EF Core materialization.
    /// </summary>
    private LegalHold() => Reason = string.Empty;

    /// <summary>
    /// Gets the case the hold is on.
    /// </summary>
    public Guid? CaseFileId { get; private set; }

    /// <summary>
    /// Gets the document the hold is on.
    /// </summary>
    public Guid? DocumentId { get; private set; }

    /// <summary>
    /// Gets the reason.
    /// </summary>
    [AuditMask]
    public string Reason { get; private set; }

    /// <summary>
    /// Gets who placed the hold.
    /// </summary>
    public Guid PlacedById { get; private set; }

    /// <summary>
    /// Gets who placed the hold (when loaded).
    /// </summary>
    public Member? PlacedBy { get; private set; }

    /// <summary>
    /// Gets when the hold was placed.
    /// </summary>
    public DateTimeOffset PlacedAt { get; private set; }

    /// <summary>
    /// Gets who lifted the hold.
    /// </summary>
    public Guid? LiftedById { get; private set; }

    /// <summary>
    /// Gets when the hold was lifted.
    /// </summary>
    public DateTimeOffset? LiftedAt { get; private set; }

    /// <summary>
    /// Lifts the hold.
    /// </summary>
    /// <param name="userId">Who lifts it.</param>
    /// <param name="moment">The current moment.</param>
    public void Lift(Guid userId, DateTimeOffset moment)
    {
        if (LiftedAt is not null)
        {
            throw new DomainException(Texts.T("Цю заборону вже знято."));
        }

        LiftedById = userId;
        LiftedAt = moment;
    }
}

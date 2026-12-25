using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// The last check of the stored files of a filed document, and until when its signatures can be verified without a new
/// time-stamp.
/// </summary>
public sealed class DocumentIntegrityCheck
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentIntegrityCheck"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    public DocumentIntegrityCheck(Guid documentId) => DocumentId = documentId;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentIntegrityCheck"/> class for EF Core materialization.
    /// </summary>
    private DocumentIntegrityCheck()
    {
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets when the files were last read.
    /// </summary>
    public DateTimeOffset CheckedAt { get; private set; }

    /// <summary>
    /// Gets what was found wrong, or <see langword="null"/> when every file is the one that was stored.
    /// </summary>
    public IntegrityFailure? Failure { get; private set; }

    /// <summary>
    /// Gets when the present failure was first found.
    /// </summary>
    public DateTimeOffset? FailedAt { get; private set; }

    /// <summary>
    /// Gets when somebody took note of the present failure.
    /// </summary>
    public DateTimeOffset? AcknowledgedAt { get; private set; }

    /// <summary>
    /// Gets who took note of it.
    /// </summary>
    public Guid? AcknowledgedById { get; private set; }

    /// <summary>
    /// Gets who took note of it (when loaded).
    /// </summary>
    public Member? AcknowledgedBy { get; private set; }

    /// <summary>
    /// Gets the earliest end of the certificates the signatures rest on: the signers', their authorities' and those of the
    /// time-stamps. <see langword="null"/> without a signature or when none could be read.
    /// </summary>
    public DateTimeOffset? VerifiableUntil { get; private set; }

    /// <summary>
    /// Records a check.
    /// </summary>
    /// <param name="failure">What was found wrong, if anything.</param>
    /// <param name="verifiableUntil">Until when the signatures can be verified, when it could be told.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether a failure was found that was not known before.</returns>
    public bool Record(IntegrityFailure? failure, DateTimeOffset? verifiableUntil, DateTimeOffset moment)
    {
        var isNew = failure is not null && failure != Failure;
        if (failure is null || isNew)
        {
            FailedAt = failure is null ? null : moment;
            AcknowledgedAt = null;
            AcknowledgedById = null;
        }

        Failure = failure;
        CheckedAt = moment;
        VerifiableUntil = verifiableUntil ?? VerifiableUntil;
        return isNew;
    }

    /// <summary>
    /// Records that somebody took note of the failure.
    /// </summary>
    /// <param name="userId">Who.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether there was a failure nobody had taken note of.</returns>
    public bool Acknowledge(Guid userId, DateTimeOffset moment)
    {
        if (Failure is null || AcknowledgedAt is not null)
        {
            return false;
        }

        AcknowledgedAt = moment;
        AcknowledgedById = userId;
        return true;
    }
}

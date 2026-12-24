using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Deadlines.Domain;

/// <summary>
/// One moving of a deadline (<see cref="Document.MoveDeadline"/>): the history of the document tells it to whoever sees the
/// document. The rows are only added.
/// </summary>
public sealed class DocumentDeadlineChange : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Reason"/>.
    /// </summary>
    public const int ReasonMaxLength = 500;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentDeadlineChange"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="stage">The stage it waited on.</param>
    /// <param name="userId">Who moved the deadline.</param>
    /// <param name="previousDueAt">The former deadline, if the stage had one.</param>
    /// <param name="dueAt">The new deadline.</param>
    /// <param name="reason">Why.</param>
    /// <param name="changedAt">When.</param>
    internal DocumentDeadlineChange(Guid documentId, int stage, Guid userId, DateTimeOffset? previousDueAt, DateTimeOffset dueAt, string reason, DateTimeOffset changedAt)
    {
        DocumentId = documentId;
        Stage = stage;
        UserId = userId;
        PreviousDueAt = previousDueAt;
        DueAt = dueAt;
        Reason = Guard.Text(reason, ReasonMaxLength, "Причина перенесення строку");
        ChangedAt = changedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentDeadlineChange"/> class for EF Core materialization.
    /// </summary>
    private DocumentDeadlineChange()
    {
        Reason = string.Empty;
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the 1-based stage the document waited on.
    /// </summary>
    public int Stage { get; private set; }

    /// <summary>
    /// Gets who moved the deadline.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets who moved the deadline.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the former deadline (<see langword="null"/> when the stage had none).
    /// </summary>
    public DateTimeOffset? PreviousDueAt { get; private set; }

    /// <summary>
    /// Gets the new deadline.
    /// </summary>
    public DateTimeOffset DueAt { get; private set; }

    /// <summary>
    /// Gets why it was moved.
    /// </summary>
    [AuditMask]
    public string Reason { get; private set; }

    /// <summary>
    /// Gets when it was moved.
    /// </summary>
    public DateTimeOffset ChangedAt { get; private set; }
}

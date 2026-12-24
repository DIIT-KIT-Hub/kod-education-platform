using ODC.Modules.Documents.Contracts.Events;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Comments.Domain;

/// <summary>
/// A comment to a document, read by whoever opens it (a participant: those written since they were put on the route). The
/// comments are one list without replies.
/// </summary>
public sealed class DocumentComment : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="Body"/>.
    /// </summary>
    public const int BodyMaxLength = 2000;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentComment"/> class and tells that it was posted.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="authorId">The author.</param>
    /// <param name="body">The plain text.</param>
    public DocumentComment(Guid documentId, Guid authorId, string body)
    {
        DocumentId = documentId;
        AuthorId = authorId;
        Body = Guard.Text(body, BodyMaxLength, "Коментар");
        Raise(new DocumentCommentPosted(documentId, Id, authorId));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentComment"/> class for EF Core materialization.
    /// </summary>
    private DocumentComment()
    {
        Body = string.Empty;
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the author.
    /// </summary>
    public Guid AuthorId { get; private set; }

    /// <summary>
    /// Gets the author.
    /// </summary>
    public Member? Author { get; private set; }

    /// <summary>
    /// Gets the plain text (empty once deleted).
    /// </summary>
    [AuditMask]
    public string Body { get; private set; }

    /// <summary>
    /// Gets the moment of the last edit by the author.
    /// </summary>
    public DateTimeOffset? EditedAt { get; private set; }

    /// <summary>
    /// Gets the moment the comment was deleted: its text is gone, its place in the list stays.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>
    /// Replaces the text.
    /// </summary>
    /// <param name="body">The new text.</param>
    /// <param name="moment">The current moment.</param>
    public void Edit(string body, DateTimeOffset moment)
    {
        if (DeletedAt is not null)
        {
            throw new DomainException(Texts.T("Коментар видалено."));
        }

        var text = Guard.Text(body, BodyMaxLength, "Коментар");
        if (!string.Equals(text, Body, StringComparison.Ordinal))
        {
            Body = text;
            EditedAt = moment;
        }
    }

    /// <summary>
    /// Deletes the text and keeps the placeholder.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    public void Delete(DateTimeOffset moment)
    {
        DeletedAt ??= moment;
        Body = string.Empty;
    }
}

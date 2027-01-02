using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Comments.Domain;
using ODC.Modules.Documents.Documents.Comments.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Services;

/// <summary>
/// The rules of the comments to documents (scoped): whoever opens a document reads its comments — a participant only
/// those written since they were put on the route — and writes while it is with its people: sent (in signing, signed or
/// refused), neither a draft nor in the archive.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="access">How much of a document the user reads.</param>
internal sealed class DocumentCommentDesk(OrganizationDbContext db, DocumentAccess access)
{
    /// <summary>
    /// The error code of a comment to a document that takes none now.
    /// </summary>
    public const string ClosedErrorCode = "comments_closed";

    /// <summary>
    /// Whether a document takes comments now.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsOpen(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Status is DocumentStatus.InSigning or DocumentStatus.Signed or DocumentStatus.Approved or DocumentStatus.Rejected;
    }

    /// <summary>
    /// The refusal of a change of the comments of a draft or an archived document.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Closed() => Error.Conflict(Texts.T("Коментувати можна лише надісланий документ, який не в архіві."), ClosedErrorCode);

    /// <summary>
    /// The refusal of a comment of somebody only a deal room shows the document to: they have the chat of the room.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error ReadingOnly() => Error.Forbidden(Texts.T("Угода відкриває Вам цей документ лише для читання. Обговоріть його в чаті угоди."));

    /// <summary>
    /// The error of a comment the user does not see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CommentNotFound() => Error.NotFound(Texts.T("Коментар не знайдено."));

    /// <summary>
    /// The comments of a document the user reads.
    /// </summary>
    /// <param name="reading">How much of the document they read.</param>
    /// <returns>The comments.</returns>
    public IQueryable<DocumentComment> Of(DocumentReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var id = reading.Document.Id;
        var comments = db.DocumentComments.Where(c => c.DocumentId == id);
        return reading.Since is { } since ? comments.Where(c => c.CreatedAt >= since) : comments;
    }

    /// <summary>
    /// Finds a comment to change: one the user reads, not deleted yet, of a document that takes comments.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document and the tracked comment, or the refusal.</returns>
    public async Task<Result<(Document Document, DocumentComment Comment)>> FindToChangeAsync(Guid documentId, Guid commentId, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(documentId, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var comment = await Of(reading).FirstOrDefaultAsync(c => c.Id == commentId && c.DeletedAt == null, cancellationToken);
        if (comment is null)
        {
            return CommentNotFound();
        }

        if (!IsOpen(reading.Document))
        {
            return Closed();
        }

        return (reading.Document, comment);
    }
}

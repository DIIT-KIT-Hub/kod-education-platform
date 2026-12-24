using ODC.Modules.Documents.Documents.Comments.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Commands.DeleteDocumentComment;

/// <summary>
/// Deletes the text and keeps the placeholder.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="comments">The rules of the comments.</param>
/// <param name="desk">Who manages the document.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="domainEvents">Tells that the comment is no more.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DeleteDocumentCommentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentCommentDesk comments,
    DocumentService desk,
    IAuditLogger audit,
    DomainEvents domainEvents,
    TimeProvider timeProvider) : IRequestHandler<DeleteDocumentCommentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteDocumentCommentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await comments.FindToChangeAsync(request.DocumentId, request.CommentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (document, comment) = found.Value;
        var own = comment.AuthorId == currentUser.Id;
        if (!own && !await desk.MayManageAsync(document, cancellationToken))
        {
            return Error.Forbidden(Texts.T("Видаляти чужі коментарі можуть лише автор документа та ті, хто керує документами."));
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            comment.Delete(timeProvider.GetUtcNow());

            // The trail names whose comment it was, never its words.
            var details = own ? document.RegistrationNumber : $"{document.RegistrationNumber}: коментар автора {comment.AuthorId}";
            audit.Add(AuditActions.DocumentCommentDeleted, nameof(Document), document.Id.ToString(), details);
            domainEvents.Raise(new ContentDeleted(comment.Id));
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}

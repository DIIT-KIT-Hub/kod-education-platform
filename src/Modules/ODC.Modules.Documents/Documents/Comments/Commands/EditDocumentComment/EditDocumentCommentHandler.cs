using ODC.Modules.Documents.Documents.Comments.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Comments.Commands.EditDocumentComment;

/// <summary>
/// Changes the text; the same text again changes nothing.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="comments">The rules of the comments.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class EditDocumentCommentHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentCommentDesk comments, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<EditDocumentCommentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EditDocumentCommentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await comments.FindToChangeAsync(request.DocumentId, request.CommentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (document, comment) = found.Value;
        if (comment.AuthorId != currentUser.Id)
        {
            return Error.Forbidden(Texts.T("Редагувати можна лише власні коментарі."));
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            comment.Edit(request.Body, timeProvider.GetUtcNow());
            if (db.ChangeTracker.HasChanges())
            {
                audit.Add(AuditActions.DocumentCommentEdited, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Result.Success();
        });
    }
}

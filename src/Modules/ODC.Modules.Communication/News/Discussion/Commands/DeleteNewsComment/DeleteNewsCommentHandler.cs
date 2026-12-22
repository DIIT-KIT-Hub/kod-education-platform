using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;

/// <summary>
/// Deletes the comment and the placeholders it kept.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">The discussion rights.</param>
/// <param name="audit">The audit logger (moderation).</param>
/// <param name="events">Tells that the comment is no more.</param>
internal sealed class DeleteNewsCommentHandler(MasterDbContext db, ICurrentUser currentUser, DiscussionAccess access, IAuditLogger audit, DomainEvents events)
    : IRequestHandler<DeleteNewsCommentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteNewsCommentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var commentId = request.CommentId;
        var comment = await db.NewsComments.FirstOrDefaultAsync(c => c.Id == commentId && c.ArticleId == request.ArticleId, cancellationToken);
        var rights = comment is null || comment.IsDeleted ? null : await access.GetRightsAsync(comment.ArticleId, cancellationToken);
        if (comment is null || rights is null)
        {
            return DiscussionAccess.CommentNotFound();
        }

        var own = comment.AuthorId == currentUser.Id;
        if (!own && !rights.CanModerate)
        {
            return Error.Forbidden(Texts.T("Видаляти чужі коментарі можуть лише редактори новин."));
        }

        if (!own)
        {
            // The comment's text is a person's own writing: the trail names the comment and its author, not its words.
            audit.Add(AuditActions.NewsCommentDeleted, nameof(NewsComment), comment.Id.ToString(), $"Видалено коментар до новини {comment.ArticleId} (автор {comment.AuthorId})");
        }

        // A comment with replies stays as a placeholder of its thread; otherwise nothing of it is kept.
        db.NewsReactions.RemoveRange(await db.NewsReactions.Where(r => r.CommentId == commentId).ToListAsync(cancellationToken));
        if (await db.NewsComments.AnyAsync(c => c.ParentId == commentId, cancellationToken))
        {
            comment.Delete();
        }
        else
        {
            db.NewsComments.Remove(comment);
        }

        // What a notification quotes of the comment goes with it (audit OBJ-07).
        events.Raise(new ContentDeleted(commentId));
        await db.SaveChangesAsync(cancellationToken);

        // A deleted comment kept only for this reply goes too once its branch is empty, up the thread.
        var parentId = comment.ParentId;
        while (parentId is { } id)
        {
            var parent = await db.NewsComments.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (parent is null || !parent.IsDeleted || await db.NewsComments.AnyAsync(c => c.ParentId == id, cancellationToken))
            {
                break;
            }

            parentId = parent.ParentId;
            db.NewsComments.Remove(parent);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}

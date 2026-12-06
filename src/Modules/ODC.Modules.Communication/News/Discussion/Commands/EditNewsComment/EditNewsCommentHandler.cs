using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.EditNewsComment;

/// <summary>
/// Saves the new text of an own comment.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">The discussion rights.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class EditNewsCommentHandler(OrganizationDbContext db, ICurrentUser currentUser, DiscussionAccess access, TimeProvider timeProvider)
    : IRequestHandler<EditNewsCommentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EditNewsCommentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var comment = await db.NewsComments.FirstOrDefaultAsync(c => c.Id == request.CommentId && c.ArticleId == request.ArticleId, cancellationToken);
        if (comment is null || comment.IsDeleted || await access.GetRightsAsync(comment.ArticleId, cancellationToken) is null)
        {
            return DiscussionAccess.CommentNotFound();
        }

        if (comment.AuthorId != currentUser.Id)
        {
            return Error.Forbidden(Texts.T("Редагувати можна лише власні коментарі."));
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            comment.Edit(request.Body, timeProvider.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}

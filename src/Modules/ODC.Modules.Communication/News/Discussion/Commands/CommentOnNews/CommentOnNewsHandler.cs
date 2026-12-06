using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;

/// <summary>
/// Saves the comment, tells the article's open pages and the author answered.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">The discussion rights.</param>
internal sealed class CommentOnNewsHandler(OrganizationDbContext db, ICurrentUser currentUser, DiscussionAccess access)
    : IRequestHandler<CommentOnNewsCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CommentOnNewsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var articleId = request.ArticleId;
        var rights = await access.GetRightsAsync(articleId, cancellationToken);
        if (rights is null || currentUser.Id is not { } me)
        {
            return DiscussionAccess.ArticleNotFound();
        }

        if (!rights.CanComment)
        {
            return Error.Validation(Texts.T("Коментарі до цієї новини вимкнено."));
        }

        NewsComment? parent = null;
        if (request.ParentId is { } replyTo)
        {
            parent = await db.NewsComments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == replyTo && c.ArticleId == articleId, cancellationToken);
            if (parent is null)
            {
                return DiscussionAccess.CommentNotFound();
            }
        }

        await access.EnsurePresentAsync(cancellationToken);
        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var comment = new NewsComment(articleId, me, parent, request.Body);
            db.NewsComments.Add(comment);
            await db.SaveChangesAsync(cancellationToken);
            return comment.Id;
        });
    }
}

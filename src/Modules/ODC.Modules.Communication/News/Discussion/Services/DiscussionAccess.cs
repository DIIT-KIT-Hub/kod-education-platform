using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Services;

/// <summary>
/// Who may read an article's discussion and what they may do in it: every signed-in person sees the discussions of
/// published articles, whoever manages the news (<c>news.manage</c>) also of drafts and may delete any comment.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class DiscussionAccess(MasterDbContext db, ICurrentUser currentUser)
{
    /// <summary>
    /// The default number of threads per page.
    /// </summary>
    public const int PageSize = 10;

    /// <summary>
    /// The largest page a client may ask for.
    /// </summary>
    public const int MaxPageSize = 50;

    /// <summary>
    /// The error of an article the user cannot read.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error ArticleNotFound() => Error.NotFound(Texts.T("Новину не знайдено."));

    /// <summary>
    /// The error of a missing or deleted comment.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CommentNotFound() => Error.NotFound(Texts.T("Коментар не знайдено."));

    /// <summary>
    /// Checks that the current user may read an article and returns what they may do with its discussion.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions, or <see langword="null"/> when the article is not readable.</returns>
    public async Task<Rights?> GetRightsAsync(Guid articleId, CancellationToken cancellationToken)
    {
        var article = await db.NewsArticles.AsNoTracking()
            .Where(a => a.Id == articleId)
            .Select(static a => new { IsPublished = a.PublishedAt != null, a.AllowComments })
            .FirstOrDefaultAsync(cancellationToken);
        var canManage = currentUser.Has(Permissions.News.Manage);
        if (article is null || (!article.IsPublished && !canManage))
        {
            return null;
        }

        return new Rights(article.IsPublished, article.IsPublished && article.AllowComments, canManage);
    }

    /// <summary>
    /// What the current user may do with a discussion.
    /// </summary>
    /// <param name="CanReact">Whether reactions are possible (the article is published).</param>
    /// <param name="CanComment">Whether comments are open.</param>
    /// <param name="CanModerate">Whether the user manages the news and may delete any comment.</param>
    public sealed record Rights(bool CanReact, bool CanComment, bool CanModerate);
}

using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// Reads an article for reading: a published one, or a draft for whoever manages the news.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="desk">The shared news rules.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class GetNewsArticleBySlugHandler(MasterDbContext db, NewsService desk, ICurrentUser currentUser) : IRequestHandler<GetNewsArticleBySlugQuery, Result<NewsArticleDto>>
{
    /// <inheritdoc />
    public async Task<Result<NewsArticleDto>> HandleAsync(GetNewsArticleBySlugQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var article = await db.NewsArticles.AsNoTracking().Include(static a => a.Author).Include(static a => a.Category).FirstOrDefaultAsync(a => a.Slug == request.Slug, cancellationToken);
        var canManage = currentUser.Has(Permissions.News.Manage);
        if (article is null || (!article.IsPublished && !canManage))
        {
            return NewsService.NotFound();
        }

        return desk.MapToDto(article, canManage, await db.NewsViews.CountAsync(v => v.ArticleId == article.Id, cancellationToken));
    }
}

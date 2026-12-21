using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// Reads an article for editing.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="desk">The shared news rules.</param>
internal sealed class GetNewsArticleForEditHandler(MasterDbContext db, NewsService desk) : IRequestHandler<GetNewsArticleForEditQuery, Result<NewsArticleDto>>
{
    /// <inheritdoc />
    public async Task<Result<NewsArticleDto>> HandleAsync(GetNewsArticleForEditQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var article = await db.NewsArticles.AsNoTracking().Include(static a => a.Author).Include(static a => a.Category).FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);
        return article is null
            ? NewsService.NotFound()
            : desk.MapToDto(article, canManage: true, await db.NewsViews.CountAsync(v => v.ArticleId == article.Id, cancellationToken));
    }
}

using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// Reads an article for editing when it is in the scope.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="desk">The shared news rules.</param>
internal sealed class GetNewsArticleForEditHandler(OrganizationDbContext db, NewsService desk) : IRequestHandler<GetNewsArticleForEditQuery, Result<NewsArticleDto>>
{
    /// <inheritdoc />
    public async Task<Result<NewsArticleDto>> HandleAsync(GetNewsArticleForEditQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var article = await db.NewsArticles.AsNoTracking().Include(static a => a.Author).Include(static a => a.Organization).FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);
        if (article is null)
        {
            return NewsService.NotFound();
        }

        return NewsService.CanManage(article, await desk.GetManageScopeAsync(cancellationToken))
            ? desk.MapToDto(article, canManage: true, await db.NewsViews.CountAsync(v => v.ArticleId == article.Id, cancellationToken))
            : Error.Forbidden(Texts.T(NewsService.OutsideScopeMessage));
    }
}

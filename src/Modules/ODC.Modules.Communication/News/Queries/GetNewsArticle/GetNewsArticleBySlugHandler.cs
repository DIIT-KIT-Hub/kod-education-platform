using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// Reads an article for reading.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="desk">The shared news rules.</param>
/// <param name="organization">The organization of the request (a guest reads only its news of the whole cabinet).</param>
internal sealed class GetNewsArticleBySlugHandler(OrganizationDbContext db, NewsService desk, OrganizationContext organization) : IRequestHandler<GetNewsArticleBySlugQuery, Result<NewsArticleDto>>
{
    /// <inheritdoc />
    public async Task<Result<NewsArticleDto>> HandleAsync(GetNewsArticleBySlugQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var article = await db.NewsArticles.AsNoTracking().Include(static a => a.Author).Include(static a => a.Organization).FirstOrDefaultAsync(a => a.Slug == request.Slug, cancellationToken);
        var canManage = article is not null && NewsService.CanManage(article, await desk.GetManageScopeAsync(cancellationToken));
        if (article is null || (!article.IsPublished && !canManage) || (organization.Access == OrganizationAccess.Guest && article.OrganizationId is not null))
        {
            return NewsService.NotFound();
        }

        return desk.MapToDto(article, canManage, await db.NewsViews.CountAsync(v => v.ArticleId == article.Id, cancellationToken));
    }
}

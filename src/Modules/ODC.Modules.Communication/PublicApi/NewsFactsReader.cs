using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.PublicApi;

/// <summary>
/// The Communication module's answers to other modules about the cabinet's news.
/// </summary>
/// <param name="master">The master database (the news live there).</param>
internal sealed class NewsFactsReader(MasterDbContext master) : INewsFacts
{
    /// <inheritdoc />
    public async Task<NewsReplyFactsDto?> GetReplyAsync(Guid articleId, Guid commentId, CancellationToken cancellationToken)
    {
        var article = await master.NewsArticles.Where(a => a.Id == articleId).Select(static a => new { a.Title, a.Slug }).FirstOrDefaultAsync(cancellationToken);
        var body = await master.NewsComments.Where(c => c.Id == commentId).Select(static c => c.Body).FirstOrDefaultAsync(cancellationToken);
        return article is null || body is null ? null : new NewsReplyFactsDto(article.Title, article.Slug, body);
    }
}

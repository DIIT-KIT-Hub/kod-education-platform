using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.RecordNewsView;

/// <summary>
/// Counts each reader once, in one statement that bears two tabs at the same moment. A view is no change of anybody's
/// data: the audit trail has no entry of it.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RecordNewsViewHandler(MasterDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<RecordNewsViewCommand, Result<NewsViewCountDto>>
{
    /// <inheritdoc />
    public async Task<Result<NewsViewCountDto>> HandleAsync(RecordNewsViewCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var id = request.Id;
        if (!await db.NewsArticles.AnyAsync(a => a.Id == id && a.PublishedAt != null, cancellationToken))
        {
            return NewsService.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO news_views (article_id, user_id, viewed_at) SELECT a.id, u.id, {now} FROM news_articles a JOIN users u ON u.id = {me} WHERE a.id = {id} ON CONFLICT DO NOTHING",
            cancellationToken);
        return new NewsViewCountDto(await db.NewsViews.CountAsync(v => v.ArticleId == id, cancellationToken));
    }
}

using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.RecordNewsView;

/// <summary>
/// Counts each reader once, in one statement that bears two tabs at the same moment. Only people this organization
/// knows are counted (a reader from another one, who takes no part here, has no copy in its members). A view is no change
/// of anybody's data: the audit trail has no entry of it.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="organization">The organization of the request (a guest reads only its news of the whole cabinet).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RecordNewsViewHandler(OrganizationDbContext db, ICurrentUser currentUser, OrganizationContext organization, TimeProvider timeProvider)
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
        var guest = organization.Access == OrganizationAccess.Guest;
        if (!await db.NewsArticles.AnyAsync(a => a.Id == id && a.PublishedAt != null && (!guest || a.OrganizationId == null), cancellationToken))
        {
            return NewsService.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO news_views (article_id, user_id, viewed_at) SELECT a.id, m.id, {now} FROM news_articles a JOIN members m ON m.id = {me} WHERE a.id = {id} ON CONFLICT DO NOTHING",
            cancellationToken);
        return new NewsViewCountDto(await db.NewsViews.CountAsync(v => v.ArticleId == id, cancellationToken));
    }
}

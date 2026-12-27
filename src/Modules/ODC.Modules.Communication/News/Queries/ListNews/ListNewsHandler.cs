using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.ListNews;

/// <summary>
/// Filters, sorts and pages the articles with their counters.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ListNewsHandler(MasterDbContext db, ICurrentUser currentUser) : IRequestHandler<ListNewsQuery, Result<PagedResult<NewsListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<NewsListItemDto>>> HandleAsync(ListNewsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var drafts = request.IncludeDrafts == true && currentUser.Has(Permissions.News.Manage);
        var articles = db.NewsArticles.AsNoTracking();
        if (!drafts)
        {
            articles = articles.Where(static a => a.PublishedAt != null);
        }

        if (request.Category is { } category)
        {
            articles = articles.Where(a => a.Category!.Code == category);
        }

        if (request.Search is { } search)
        {
            var term = search;
            articles = articles.Where(a => a.Title.Contains(term) || a.Summary.Contains(term));
        }

        return await Order(articles, request).ToPagedResultAsync(Project, request, cancellationToken);
    }

    /// <summary>
    /// Orders articles as the list asks (pinned and newest first by default). By the state the drafts come first, then the
    /// published ones, the pinned ones of either after the others; a draft was never published, so by that day the drafts
    /// stand last in both directions.
    /// </summary>
    /// <param name="articles">The articles.</param>
    /// <param name="request">The sorting.</param>
    /// <returns>The ordered articles.</returns>
    private static IQueryable<NewsArticle> Order(IQueryable<NewsArticle> articles, ListNewsQuery request) => (request.SortBy switch
    {
        "title" => articles.OrderByDirection(static a => a.Title, request.IsDescending),
        "updated" => articles.OrderByDirection(static a => a.UpdatedAt ?? a.CreatedAt, request.IsDescending),
        "status" => articles
            .OrderByDirection(static a => (a.PublishedAt == null ? 0 : 2) + (a.IsPinned ? 1 : 0), request.IsDescending)
            .ThenByDescending(static a => a.UpdatedAt ?? a.CreatedAt),
        "published" => request.IsDescending
            ? articles.OrderBy(static a => a.PublishedAt == null).ThenByDescending(static a => a.PublishedAt)
            : articles.OrderBy(static a => a.PublishedAt == null).ThenBy(static a => a.PublishedAt),
        "author" => (request.IsDescending
                ? articles.OrderByDescending(static a => a.Author!.LastName).ThenByDescending(static a => a.Author!.FirstName).ThenByDescending(static a => a.Author!.MiddleName)
                : articles.OrderBy(static a => a.Author!.LastName).ThenBy(static a => a.Author!.FirstName).ThenBy(static a => a.Author!.MiddleName))
            .ThenByDescending(static a => a.UpdatedAt ?? a.CreatedAt),
        _ => articles.OrderByDescending(static a => a.IsPinned).ThenByDescending(static a => a.PublishedAt ?? a.CreatedAt),
    }).ThenById();

    /// <summary>
    /// Projects articles into list items.
    /// </summary>
    /// <param name="articles">The ordered articles.</param>
    /// <returns>The items.</returns>
    private IQueryable<NewsListItemDto> Project(IQueryable<NewsArticle> articles)
        => articles
            .Select(a => new NewsListItemDto(
                a.Id,
                a.Slug,
                a.Title,
                a.Summary,
                new NewsCategoryDto(a.Category!.Code, StoredText.Display(a.Category.Name)),
                a.CoverImageUrl,
                a.IsPinned,
                a.PublishedAt,
                a.Author!.LastName + " " + a.Author.FirstName,
                a.Author.PhotoId,
                a.UpdatedAt ?? a.CreatedAt,
                db.Set<NewsComment>().Count(c => c.ArticleId == a.Id && !c.IsDeleted),
                db.Set<NewsReaction>().Count(r => r.ArticleId == a.Id && r.CommentId == null),
                db.Set<NewsView>().Count(v => v.ArticleId == a.Id)));
}

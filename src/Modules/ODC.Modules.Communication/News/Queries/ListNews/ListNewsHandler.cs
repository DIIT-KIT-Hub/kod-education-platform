using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.ListNews;

/// <summary>
/// Filters, sorts and pages the articles with their counters.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared news rules.</param>
/// <param name="general">Reads the news of the whole cabinet held by other organizations.</param>
/// <param name="organization">The organization of the request (a guest sees only its news of the whole cabinet).</param>
internal sealed class ListNewsHandler(OrganizationDbContext db, ICurrentUser currentUser, NewsService desk, GeneralNews general, OrganizationContext organization) : IRequestHandler<ListNewsQuery, Result<PagedResult<NewsListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<NewsListItemDto>>> HandleAsync(ListNewsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var drafts = request.IncludeDrafts == true && currentUser.Has(Permissions.News.Manage);
        var articles = Filter(db.NewsArticles.AsNoTracking(), request, drafts);
        if (drafts)
        {
            articles = NewsService.FilterManageable(articles, await desk.GetManageScopeAsync(cancellationToken));
        }
        else if (organization.Access == OrganizationAccess.Guest)
        {
            articles = articles.Where(static a => a.OrganizationId == null);
        }

        if (drafts)
        {
            return await Project(Order(articles, request), db).ToPagedResultAsync(request, cancellationToken);
        }

        // The news of the whole cabinet written in other organizations join the page (each gives at most the page's end).
        if (request.TooFarForMerge(1 + await general.CountOthersAsync(cancellationToken)) is { } tooFar)
        {
            return tooFar;
        }

        var upTo = request.CurrentPage * request.CurrentPageSize;
        var total = await articles.CountAsync(cancellationToken);
        var candidates = await Project(Order(articles, request), db).Take(upTo).ToListAsync(cancellationToken);
        foreach (var other in await general.ReadFromOthersAsync(
            async otherDb =>
            {
                var theirs = Filter(otherDb.NewsArticles.AsNoTracking().Where(static a => a.OrganizationId == null), request, drafts: false);
                return (Count: await theirs.CountAsync(cancellationToken), Items: await Project(Order(theirs, request), otherDb).Take(upTo).ToListAsync(cancellationToken));
            },
            cancellationToken))
        {
            total += other.Value.Count;
            candidates.AddRange(other.Value.Items.Select(i => i with { OrganizationCode = other.Organization.Code }));
        }

#pragma warning disable S6966 // A list in memory, ordered by the same rules as the database's: nothing to await.
        var page = Order(candidates.AsQueryable(), request).Skip((request.CurrentPage - 1) * request.CurrentPageSize).Take(request.CurrentPageSize).ToList();
#pragma warning restore S6966
        return new PagedResult<NewsListItemDto>(page, request.CurrentPage, request.CurrentPageSize, total);
    }

    /// <summary>
    /// Applies the filters of the list (published only unless drafts are asked for, category, search).
    /// </summary>
    /// <param name="articles">The articles.</param>
    /// <param name="request">The filters.</param>
    /// <param name="drafts">Whether drafts are listed too.</param>
    /// <returns>The filtered articles.</returns>
    private static IQueryable<NewsArticle> Filter(IQueryable<NewsArticle> articles, ListNewsQuery request, bool drafts)
    {
        if (!drafts)
        {
            articles = articles.Where(static a => a.PublishedAt != null);
        }

        if (request.Category is { } category)
        {
            articles = articles.Where(a => a.Category == category);
        }

        if (request.Search is { } search)
        {
            var term = search;
            articles = articles.Where(a => a.Title.Contains(term) || a.Summary.Contains(term));
        }

        return articles;
    }

    /// <summary>
    /// Orders articles as the list asks (pinned and newest first by default).
    /// </summary>
    /// <param name="articles">The articles.</param>
    /// <param name="request">The sorting.</param>
    /// <returns>The ordered articles.</returns>
    private static IQueryable<NewsArticle> Order(IQueryable<NewsArticle> articles, ListNewsQuery request) => (request.SortBy switch
    {
        "title" => articles.OrderByDirection(static a => a.Title, request.IsDescending),
        "updated" => articles.OrderByDirection(static a => a.UpdatedAt ?? a.CreatedAt, request.IsDescending),
        _ => articles.OrderByDescending(static a => a.IsPinned).ThenByDescending(static a => a.PublishedAt ?? a.CreatedAt),
    }).ThenById();

    /// <summary>
    /// Orders list items as the list asks (the merge of several organizations).
    /// </summary>
    /// <param name="items">The items.</param>
    /// <param name="request">The sorting.</param>
    /// <returns>The ordered items.</returns>
    private static IQueryable<NewsListItemDto> Order(IQueryable<NewsListItemDto> items, ListNewsQuery request) => (request.SortBy switch
    {
        "title" => items.OrderByDirection(static a => a.Title, request.IsDescending),
        "updated" => items.OrderByDirection(static a => a.UpdatedAt, request.IsDescending),
        _ => items.OrderByDescending(static a => a.IsPinned).ThenByDescending(static a => a.PublishedAt ?? a.UpdatedAt),
    }).ThenBy(static a => a.Id);

    /// <summary>
    /// Projects articles into list items.
    /// </summary>
    /// <param name="articles">The ordered articles.</param>
    /// <param name="db">Their organization's database (comments, reactions, views).</param>
    /// <returns>The items.</returns>
    private static IQueryable<NewsListItemDto> Project(IQueryable<NewsArticle> articles, OrganizationDbContext db)
        => articles
            .Select(a => new NewsListItemDto(
                a.Id,
                a.Slug,
                a.Title,
                a.Summary,
                a.Category,
                a.CoverImageUrl,
                a.IsPinned,
                a.PublishedAt,
                a.Author!.LastName + " " + a.Author.FirstName,
                a.Author.PhotoId,
                a.UpdatedAt ?? a.CreatedAt,
                a.Organization != null ? new UnitRefDto(a.Organization.Id, a.Organization.Name) : null,
                db.Set<NewsComment>().Count(c => c.ArticleId == a.Id && !c.IsDeleted),
                db.Set<NewsReaction>().Count(r => r.ArticleId == a.Id && r.CommentId == null),
                db.Set<NewsView>().Count(v => v.ArticleId == a.Id)));
}

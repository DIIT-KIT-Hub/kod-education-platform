using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Media;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Services;

/// <summary>
/// What the news slices share: the <c>news.manage</c> scope (an organization's managers edit its news, a cabinet-wide
/// manager also the news of the whole cabinet), the cover and the images of an article, slugs and the DTO.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (which unit types are organizations).</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="markdown">The Markdown renderer (articles written before the rich text editor).</param>
/// <param name="media">The image library.</param>
/// <param name="general">The index of the news of the whole cabinet.</param>
/// <param name="organization">The organization of the request (whose database holds the articles).</param>
internal sealed class NewsService(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope, IMarkdownRenderer markdown, MediaLibrary media, GeneralNews general, OrganizationContext organization)
{
    /// <summary>
    /// The error shown when an article belongs to an organization the current user does not manage the news of.
    /// </summary>
    public const string OutsideScopeMessage = "Ця новина належить організації, новинами якої Ви не керуєте.";

    /// <summary>
    /// The route group <c>/api/v1/news</c> (readers of news).
    /// </summary>
    /// <param name="api">The API group.</param>
    /// <returns>The group.</returns>
    public static RouteGroupBuilder MapNews(IEndpointRouteBuilder api) => api.MapGroup("news").RequirePermission(Permissions.News.View).WithTags("News");

    /// <summary>
    /// The error of a missing article.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Новину не знайдено."));

    /// <summary>
    /// Determines whether an article is in the scope; news of the whole cabinet belong only to the cabinet-wide scope.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="scope">The <c>news.manage</c> scope.</param>
    /// <returns><see langword="true"/> when the article may be managed.</returns>
    public static bool CanManage(NewsArticle article, AdministrationScope scope)
        => scope.IsCabinetWide || (article.OrganizationId is { } organizationId && scope.Contains(organizationId));

    /// <summary>
    /// Restricts a query to the articles of the scope: every article in the cabinet-wide scope, otherwise the articles of
    /// its organizations.
    /// </summary>
    /// <param name="articles">The query.</param>
    /// <param name="scope">The <c>news.manage</c> scope.</param>
    /// <returns>The restricted query.</returns>
    public static IQueryable<NewsArticle> FilterManageable(IQueryable<NewsArticle> articles, AdministrationScope scope)
    {
        if (scope.Units is not { } scoped)
        {
            return articles;
        }

        var units = scoped.ToList();
        return articles.Where(a => a.OrganizationId != null && units.Contains(a.OrganizationId.Value));
    }

    /// <summary>
    /// Brings the index of the news of the whole cabinet in line with an article after it was saved or deleted (other
    /// organizations list such an article from this one).
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="deleted">Whether it was deleted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task UpdateIndexAsync(NewsArticle article, bool deleted, CancellationToken cancellationToken) => general.SyncAsync(article, deleted, cancellationToken);

    /// <summary>
    /// Returns where <c>news.manage</c> of the current user applies.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    public Task<AdministrationScope> GetManageScopeAsync(CancellationToken cancellationToken)
        => accessScope.GetAdministrationScopeAsync(Permissions.News.Manage, cancellationToken);

    /// <summary>
    /// Validates the organization of an article: an organization in the scope, or none (the whole cabinet) for the
    /// cabinet-wide scope.
    /// </summary>
    /// <param name="organizationId">The requested organization.</param>
    /// <param name="scope">The <c>news.manage</c> scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public async Task<Error?> ValidateOrganizationAsync(Guid? organizationId, AdministrationScope scope, CancellationToken cancellationToken)
    {
        if (organizationId is not { } id)
        {
            return scope.IsCabinetWide ? null : Error.Forbidden(Texts.T("Новини для всього кабінету публікує лише адміністратор усіх організацій. Оберіть свою організацію."));
        }

        var organizationTypes = await catalog.GetOrganizationTypeIdsAsync(cancellationToken);
        if (!await db.OrganizationUnits.AnyAsync(u => u.Id == id && organizationTypes.Contains(u.TypeId), cancellationToken))
        {
            return Error.Validation(Texts.T("Оберіть організацію новини."));
        }

        return scope.Contains(id) ? null : Error.Forbidden(Texts.T("Ви можете публікувати новини лише своїх організацій."));
    }

    /// <summary>
    /// Optimizes and sets a new cover image or removes the existing one (an uploaded cover is removed with the other
    /// unused images by <see cref="SyncImagesAsync"/>, an old public file right away).
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="command">The article data.</param>
    /// <param name="me">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error when the image is invalid; otherwise <see langword="null"/>.</returns>
    public async Task<Error?> SetCoverAsync(NewsArticle article, SaveNewsCommand command, Guid me, CancellationToken cancellationToken)
    {
        if (command.CoverImage is { } image)
        {
            var added = await media.AddAsync(image, MediaPurpose.News, me, crop: null, cancellationToken);
            if (!added.IsSuccess)
            {
                return added.Error;
            }

            added.Value.AttachTo(article.Id, organization.Require().Id);
            article.SetCover(MediaUrls.Of(added.Value.Id));
        }
        else if (command.RemoveCover)
        {
            article.SetCover(null);
        }

        return null;
    }

    /// <summary>
    /// Attaches the uploaded images the article uses (text, galleries, cover) and removes those it no longer uses. Only
    /// the editor's own uploads can join an article: an image of someone else's draft stays theirs.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="me">The editor.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the images are tracked.</returns>
    public async Task SyncImagesAsync(NewsArticle article, Guid me, CancellationToken cancellationToken)
    {
        var here = organization.Require().Id;
        var used = MediaUrls.IdsIn(article.Body).ToHashSet();
        if (MediaUrls.TryParse(article.CoverImageUrl, out var cover))
        {
            used.Add(cover);
        }

        var ids = used.ToList();
        var candidates = await media.Files
            .Where(m => m.Purpose == MediaPurpose.News && (m.NewsArticleId == article.Id || (m.NewsArticleId == null && m.OwnerId == me && ids.Contains(m.Id))))
            .ToListAsync(cancellationToken);
        foreach (var image in candidates)
        {
            if (used.Contains(image.Id))
            {
                image.AttachTo(article.Id, here);
            }
            else
            {
                media.Remove(image);
            }
        }
    }

    /// <summary>
    /// Generates a slug that is not used by another article.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unique slug.</returns>
    public async Task<string> CreateUniqueSlugAsync(string title, CancellationToken cancellationToken)
    {
        var baseSlug = Slug.From(title ?? string.Empty, 120);
        var slug = baseSlug;
        for (var attempt = 2; await db.NewsArticles.AnyAsync(a => a.Slug == slug, cancellationToken); attempt++)
        {
            slug = $"{baseSlug}-{attempt}";
        }

        return slug;
    }

    /// <summary>
    /// Maps an entity to its DTO.
    /// </summary>
    /// <param name="article">The article with its author and organization.</param>
    /// <param name="canManage">Whether the current user may edit the article.</param>
    /// <param name="viewCount">How many readers opened the article.</param>
    /// <returns>The DTO.</returns>
    public NewsArticleDto MapToDto(NewsArticle article, bool canManage, int viewCount) => new(
        article.Id,
        article.Slug,
        article.Title,
        article.Summary,
        article.Body,
        article.BodyFormat,
        article.BodyFormat == NewsBodyFormat.Html ? article.Body : markdown.ToHtml(article.Body),
        article.Category,
        article.CoverImageUrl,
        article.IsPinned,
        article.PublishedAt,
        new UserRefDto(article.AuthorId, article.Author?.FullName ?? string.Empty, article.Author?.PhotoId),
        article.UpdatedAt ?? article.CreatedAt,
        article.Organization is { } organization ? new UnitRefDto(organization.Id, organization.Name) : null,
        article.AllowComments,
        viewCount,
        canManage);
}

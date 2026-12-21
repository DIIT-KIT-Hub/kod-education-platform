using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Media;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Services;

/// <summary>
/// What the news slices share: the cover and the images of an article, slugs and the DTO.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="markdown">The Markdown renderer (articles written before the rich text editor).</param>
/// <param name="media">The image library.</param>
internal sealed class NewsService(MasterDbContext db, IMarkdownRenderer markdown, MediaLibrary media)
{
    /// <summary>
    /// The error of a missing article.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Новину не знайдено."));

    /// <summary>
    /// Describes a category in the interface language.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The DTO.</returns>
    public static NewsCategoryDto Describe(NewsCategory category) => new(category.Code, StoredText.Display(category.Name));

    /// <summary>
    /// Finds the key of the category a request names by its code.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key, or the error of an unknown category.</returns>
    public async Task<Result<short>> FindCategoryAsync(string code, CancellationToken cancellationToken)
    {
        var id = await db.Set<NewsCategory>().Where(c => c.Code == code).Select(static c => (short?)c.Id).FirstOrDefaultAsync(cancellationToken);
        return id is { } found ? found : Error.Validation(Texts.T("Невідома категорія новин «{0}».", code));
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

            added.Value.AttachTo(article.Id);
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
                image.AttachTo(article.Id);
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
    /// <param name="article">The article with its author.</param>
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
        Describe(article.Category!),
        article.CoverImageUrl,
        article.IsPinned,
        article.PublishedAt,
        new UserRefDto(article.AuthorId, article.Author?.FullName ?? string.Empty, article.Author?.PhotoId),
        article.UpdatedAt ?? article.CreatedAt,
        article.AllowComments,
        viewCount,
        canManage);
}

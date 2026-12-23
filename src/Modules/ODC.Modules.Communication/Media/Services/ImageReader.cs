using System.Net.Mime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;

namespace ODC.Modules.Communication.Media.Services;

/// <summary>
/// Serves the renditions of an image to those who may see it: a profile photo to everyone, a news image to those who may
/// read its article, an image not yet in an article to the one who uploaded it.
/// </summary>
/// <param name="storage">The image storage.</param>
/// <param name="db">The master database (the images).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="news">Who may read the article of a news image.</param>
internal sealed class ImageReader(IMediaStorage storage, MasterDbContext db, ICurrentUser currentUser, INewsImageAccess news)
{
    /// <summary>
    /// Streams a rendition.
    /// </summary>
    /// <param name="id">The image.</param>
    /// <param name="thumbnail">Whether the thumbnail is requested.</param>
    /// <param name="response">The response (its caching policy).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The image, 304 or 404.</returns>
    public async Task<IResult> ServeAsync(Guid id, bool thumbnail, HttpResponse response, CancellationToken cancellationToken)
    {
        var image = await db.MediaFiles.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (image is null || await GetCachePolicyAsync(image, cancellationToken) is not { } policy)
        {
            return Results.NotFound();
        }

        var stream = await storage.OpenReadAsync(id, thumbnail, cancellationToken);
        if (stream is null)
        {
            return Results.NotFound();
        }

        response.Headers.CacheControl = policy;
        var tag = new EntityTagHeaderValue($"\"{id:N}{(thumbnail ? "t" : "m")}\"");
        return Results.Stream(stream, MediaTypeNames.Image.Avif, entityTag: tag);
    }

    /// <summary>
    /// Decides whether the current user may see an image, and how long their browser may keep it: what everyone may see for
    /// good, a news image that is not published yet only with a new check every time (audit OBJ-08).
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The caching policy, or <see langword="null"/> when they may not see it.</returns>
    private async Task<string?> GetCachePolicyAsync(MediaFile image, CancellationToken cancellationToken)
    {
        if (image.Purpose != MediaPurpose.News
            || (image.NewsArticleId is { } article && await news.IsPublishedAsync(article, cancellationToken)))
        {
            return CachePolicies.PrivateImmutable;
        }

        // An image not yet in an article is its uploader's.
        var visible = image.OwnerId == currentUser.Id
            || (image.NewsArticleId is { } draft && await news.CanSeeAsync(draft, cancellationToken));
        return visible ? CachePolicies.PrivateRevalidated : null;
    }
}

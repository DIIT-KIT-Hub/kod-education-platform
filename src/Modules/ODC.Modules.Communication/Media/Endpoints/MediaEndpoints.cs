using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;

namespace ODC.Modules.Communication.Media.Endpoints;

/// <summary>
/// Serves uploaded images to signed-in users: a profile photo to everyone, a news image to those who may read its
/// article (in the organization that holds it), an image not yet in an article to the one who uploaded it. An image never
/// changes under its identifier, so browsers keep it for a year without asking again, and a repeated request is answered
/// with 304 by its entity tag.
/// </summary>
internal static class MediaEndpoints
{
    /// <summary>
    /// The caching policy of images (private: they are not public content).
    /// </summary>
    private const string CacheControl = "private, max-age=31536000, immutable";

    /// <param name="endpoints">The endpoint route builder.</param>
    extension(IEndpointRouteBuilder endpoints)
    {
        /// <summary>
        /// Maps <c>GET /media/{id}</c> (the main rendition) and <c>GET /media/{id}/thumb</c>.
        /// </summary>
        /// <returns>The endpoint convention builder.</returns>
        public IEndpointConventionBuilder MapMediaEndpoints()
        {
            var group = endpoints.MapGroup("/media");
            group.MapGet("/{id:guid}", static (Guid id, HttpContext context, IMediaStorage storage, MasterDbContext db, ICurrentUser currentUser, INewsImageAccess news) => ServeAsync(id, thumbnail: false, context, storage, db, currentUser, news));
            group.MapGet("/{id:guid}/thumb", static (Guid id, HttpContext context, IMediaStorage storage, MasterDbContext db, ICurrentUser currentUser, INewsImageAccess news) => ServeAsync(id, thumbnail: true, context, storage, db, currentUser, news));
            return group;
        }
    }

    /// <summary>
    /// Streams a rendition.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="thumbnail">Whether the thumbnail is requested.</param>
    /// <param name="context">The HTTP context.</param>
    /// <param name="storage">The image storage.</param>
    /// <param name="db">The master database (the images).</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="news">Who may read the article of a news image.</param>
    /// <returns>The image, 304 or 404.</returns>
    private static async Task<IResult> ServeAsync(Guid id, bool thumbnail, HttpContext context, IMediaStorage storage, MasterDbContext db, ICurrentUser currentUser, INewsImageAccess news)
    {
        var image = await db.MediaFiles.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, context.RequestAborted);
        if (image is null || !await CanSeeAsync(image, currentUser, news, context.RequestAborted))
        {
            return Results.NotFound();
        }

        var stream = await storage.OpenReadAsync(id, thumbnail, context.RequestAborted);
        if (stream is null)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = CacheControl;
        var tag = new EntityTagHeaderValue($"\"{id:N}{(thumbnail ? "t" : "m")}\"");
        return Results.Stream(stream, "image/avif", entityTag: tag);
    }

    /// <summary>
    /// Decides whether the current user may see an image.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="news">Who may read the article of a news image.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    private static async Task<bool> CanSeeAsync(MediaFile image, ICurrentUser currentUser, INewsImageAccess news, CancellationToken cancellationToken)
    {
        if (image.Purpose != MediaPurpose.News || image.OwnerId == currentUser.Id)
        {
            return true;
        }

        // An image not yet in an article is its uploader's; one attached before its organization was recorded is served
        // as before (to signed-in users).
        return image.NewsArticleId is { } articleId
            && (image.OrganizationId is not { } organizationId || await news.CanSeeAsync(articleId, organizationId, cancellationToken));
    }
}

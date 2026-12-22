using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Media.Controllers;

/// <summary>
/// Images: the upload of a news image, and every uploaded image for signed-in users — a profile photo for everyone, a news
/// image for those who may read its article, an image not yet in an article for the one
/// who uploaded it. An image never changes under its identifier, so browsers keep it for a year without asking again, and a
/// repeated request is answered with 304 by its entity tag.
/// </summary>
[Route("api/v1/media")]
internal sealed class MediaController : ApiControllerBase
{
    /// <summary>
    /// Optimizes and stores an image (JPEG, PNG, WebP, AVIF or GIF up to 15 MB): AVIF, at most 1600 px and 100 KB,
    /// plus a thumbnail.
    /// </summary>
    /// <param name="file">The image.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stored image.</returns>
    [HttpPost]
    [RequirePermission(Permissions.News.Manage)]
    [RequestSizeLimit(UploadRequestLimits.Image)]
    public async Task<Results<Ok<MediaDto>, ProblemHttpResult>> UploadNewsImageAsync(
        IFormFile file,
        IRequestHandler<UploadNewsImageCommand, Result<MediaDto>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        return (await handler.HandleAsync(new UploadNewsImageCommand(new FileUpload(content, file.FileName, file.ContentType, file.Length)), cancellationToken)).ToOk();
    }

    /// <summary>
    /// Serves the main rendition of an image (outside the API: pages and articles name this address).
    /// </summary>
    /// <param name="id">The image.</param>
    /// <param name="storage">The image storage.</param>
    /// <param name="db">The master database (the images).</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="news">Who may read the article of a news image.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The image, 304 or 404.</returns>
    [HttpGet("/media/{id:guid}")]
    public Task<IResult> GetImageAsync(Guid id, IMediaStorage storage, MasterDbContext db, ICurrentUser currentUser, INewsImageAccess news, CancellationToken cancellationToken)
        => ServeAsync(id, thumbnail: false, storage, db, currentUser, news, cancellationToken);

    /// <summary>
    /// Serves the thumbnail of an image.
    /// </summary>
    /// <param name="id">The image.</param>
    /// <param name="storage">The image storage.</param>
    /// <param name="db">The master database (the images).</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="news">Who may read the article of a news image.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The image, 304 or 404.</returns>
    [HttpGet("/media/{id:guid}/thumb")]
    public Task<IResult> GetThumbnailAsync(Guid id, IMediaStorage storage, MasterDbContext db, ICurrentUser currentUser, INewsImageAccess news, CancellationToken cancellationToken)
        => ServeAsync(id, thumbnail: true, storage, db, currentUser, news, cancellationToken);

    /// <summary>
    /// Decides whether the current user may see an image, and how long their browser may keep it: what everyone may see for
    /// good, a news image that is not published yet only with a new check every time (audit OBJ-08).
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="news">Who may read the article of a news image.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cache policy, or <see langword="null"/> when the user may not see the image.</returns>
    private static async Task<string?> GetCachePolicyAsync(MediaFile image, ICurrentUser currentUser, INewsImageAccess news, CancellationToken cancellationToken)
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

    /// <summary>
    /// Streams a rendition.
    /// </summary>
    /// <param name="id">The image.</param>
    /// <param name="thumbnail">Whether the thumbnail is requested.</param>
    /// <param name="storage">The image storage.</param>
    /// <param name="db">The master database (the images).</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="news">Who may read the article of a news image.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The image, 304 or 404.</returns>
    private async Task<IResult> ServeAsync(Guid id, bool thumbnail, IMediaStorage storage, MasterDbContext db, ICurrentUser currentUser, INewsImageAccess news, CancellationToken cancellationToken)
    {
        var image = await db.MediaFiles.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (image is null || await GetCachePolicyAsync(image, currentUser, news, cancellationToken) is not { } policy)
        {
            return Results.NotFound();
        }

        var stream = await storage.OpenReadAsync(id, thumbnail, cancellationToken);
        if (stream is null)
        {
            return Results.NotFound();
        }

        Response.Headers.CacheControl = policy;
        var tag = new EntityTagHeaderValue($"\"{id:N}{(thumbnail ? "t" : "m")}\"");
        return Results.Stream(stream, MediaTypeNames.Image.Avif, entityTag: tag);
    }
}

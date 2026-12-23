using ODC.Modules.Communication.Media.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Communication.Media.Queries.GetImage;

/// <summary>
/// <c>GET /media/{id}/thumb</c> (outside the API: pages and articles name this address).
/// </summary>
internal sealed class GetThumbnailEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/thumb", HandleAsync);

    /// <summary>
    /// Serves the thumbnail of an image.
    /// </summary>
    /// <param name="id">The image.</param>
    /// <param name="images">Serves the images.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The image, 304 or 404.</returns>
    private static Task<IResult> HandleAsync(Guid id, ImageReader images, HttpResponse response, CancellationToken cancellationToken)
        => images.ServeAsync(id, thumbnail: true, response, cancellationToken);
}

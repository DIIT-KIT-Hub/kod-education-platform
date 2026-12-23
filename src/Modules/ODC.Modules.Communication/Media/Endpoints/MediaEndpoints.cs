using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Modules.Communication.Media.Queries.GetImage;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Media;

namespace ODC.Modules.Communication.Media.Endpoints;

/// <summary>
/// Images: the upload of a news image, and every uploaded image for signed-in users. An image never changes under its
/// identifier, so browsers keep it for a year without asking again, and a repeated request is answered with 304 by its
/// entity tag.
/// </summary>
internal static class MediaEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/media</c> (the upload) and <c>/media</c> (the images, outside the API).
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapMedia(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/media")
            .WithTags("Media")
            .MapEndpoint<UploadNewsImageEndpoint>();

        endpoints.MapGroup(MediaUrls.Root)
            .WithTags("Media")
            .MapEndpoint<GetImageEndpoint>()
            .MapEndpoint<GetThumbnailEndpoint>();
    }
}

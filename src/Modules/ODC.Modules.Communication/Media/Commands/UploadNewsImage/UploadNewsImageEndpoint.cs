using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.Media.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.Media.Commands.UploadNewsImage;

/// <summary>
/// <c>POST /api/v1/media</c> (multipart).
/// </summary>
internal sealed class UploadNewsImageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => api.MapPost("media", HandleAsync)
            .RequirePermission(Permissions.News.Manage)
            .WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxImageSize + (64 * 1024)))
            .WithTags("Media");

    /// <summary>
    /// Optimizes and stores an image (JPEG, PNG, WebP, AVIF or GIF up to 15 MB): AVIF, at most 1600 px and 100 KB,
    /// plus a thumbnail.
    /// </summary>
    /// <param name="file">The image.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stored image.</returns>
    private static async Task<Results<Ok<MediaDto>, ProblemHttpResult>> HandleAsync(
        IFormFile file,
        IRequestHandler<UploadNewsImageCommand, Result<MediaDto>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        return (await handler.HandleAsync(new UploadNewsImageCommand(new FileUpload(content, file.FileName, file.ContentType, file.Length)), cancellationToken)).ToOk();
    }
}

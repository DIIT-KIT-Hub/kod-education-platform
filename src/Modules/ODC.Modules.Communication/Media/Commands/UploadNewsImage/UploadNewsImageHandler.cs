using ODC.Modules.Communication.Media.Dtos;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel;
using ODC.SharedKernel.Media;

namespace ODC.Modules.Communication.Media.Commands.UploadNewsImage;

/// <summary>
/// Optimizes the image (AVIF, 10–100 KB) and stores it.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="library">The image library.</param>
internal sealed class UploadNewsImageHandler(ICurrentUser currentUser, MediaLibrary library) : IRequestHandler<UploadNewsImageCommand, Result<MediaDto>>
{
    /// <inheritdoc />
    public async Task<Result<MediaDto>> HandleAsync(UploadNewsImageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Forbidden();
        }

        var added = await library.AddAsync(request.File, MediaPurpose.News, me, crop: null, cancellationToken);
        if (!added.IsSuccess)
        {
            return added.Error;
        }

        await library.SaveChangesAsync(cancellationToken);
        var media = added.Value;
        return new MediaDto(media.Id, MediaUrls.Of(media.Id), MediaUrls.ThumbnailOf(media.Id), media.Width, media.Height, media.Size);
    }
}

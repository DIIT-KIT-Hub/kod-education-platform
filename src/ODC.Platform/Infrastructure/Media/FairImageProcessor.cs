using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Puts a per-person limit in front of the image processor's shared queue: one person has at most a few of their images
/// in the queue's hands at a time, the rest of theirs wait in a short line of their own, and what does not fit in that
/// line is refused at once (<see cref="ImageProcessingException.Busy"/>). So a person who uploads a hundred photos waits
/// behind themselves and never fills the shared slots other people need (they would answer 503 <c>image_busy</c> after
/// half a minute). An upload is not read before it has both places (review R4-C01). Profile photos and other images are counted apart, as their queues are.
/// </summary>
/// <param name="inner">The processor that does the work.</param>
/// <param name="currentUser">The person who uploads.</param>
/// <param name="limits">The limits (one for the whole server).</param>
internal sealed class FairImageProcessor(IImageProcessor inner, ICurrentUser currentUser, ImageFairness limits) : IImageProcessor
{
    /// <inheritdoc />
    public async Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } person)
        {
            // The server's own work (seeding, repairs) has no person to be fair to.
            return await inner.ProcessAsync(source, length, purpose, crop, cancellationToken);
        }

        using var lease = await limits.AcquireAsync(person, purpose == MediaPurpose.Avatar, cancellationToken);
        return await inner.ProcessAsync(source, length, purpose, crop, cancellationToken);
    }
}

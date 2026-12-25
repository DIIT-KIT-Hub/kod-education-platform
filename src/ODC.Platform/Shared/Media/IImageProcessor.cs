using ODC.Platform.Shared.Domain.Media;

namespace ODC.Platform.Shared.Media;

/// <summary>
/// Converts uploaded photos into small AVIF renditions: the main one fits the size budget of its purpose
/// (10–100 KB for news images) and the thumbnail is used in lists. Metadata (EXIF, GPS) is removed.
/// </summary>
public interface IImageProcessor
{
    /// <summary>
    /// Decodes, orients, crops, resizes and encodes an image. The upload is read only once the image holds its place in the
    /// queue, so the images that wait take no memory (review R4-C01): a caller hands over the stream as it came and never
    /// reads it into memory first.
    /// </summary>
    /// <param name="source">The uploaded file, at its start (owned by the caller).</param>
    /// <param name="length">Its length in bytes, already checked against the limit of its purpose.</param>
    /// <param name="purpose">The purpose that decides the sizes (an avatar is square).</param>
    /// <param name="crop">The part of the image chosen by the user, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The renditions, or <see langword="null"/> when the file is not a supported image (JPEG, PNG, WebP, AVIF, GIF).</returns>
    /// <exception cref="ImageProcessingException">The queue is full, the processing service does not work, or the image has too many pixels or takes too long.</exception>
    Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken);
}

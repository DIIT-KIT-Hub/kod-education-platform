using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;
using ODC.Processing.Core.Images;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Puts the cabinet's words for an image into those of the encoder.
/// </summary>
internal static class ImageKinds
{
    /// <summary>
    /// The kind of a purpose.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    /// <returns>The kind.</returns>
    public static ImageKind Of(MediaPurpose purpose) => purpose switch
    {
        MediaPurpose.Avatar => ImageKind.Avatar,
        MediaPurpose.News => ImageKind.News,
        MediaPurpose.Chat => ImageKind.Chat,
        _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unknown purpose of an image."),
    };

    /// <summary>
    /// The area of a crop.
    /// </summary>
    /// <param name="crop">The part chosen by the user, if any.</param>
    /// <returns>The area, or <see langword="null"/> for the whole image.</returns>
    public static ImageArea? AreaOf(ImageCrop? crop) => crop is { } part ? new ImageArea(part.Left, part.Top, part.Width, part.Height) : null;
}

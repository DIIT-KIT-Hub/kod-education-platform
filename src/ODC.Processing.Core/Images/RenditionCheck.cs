namespace ODC.Processing.Core.Images;

/// <summary>
/// What the cabinet demands of renditions a processing service made, before it keeps them: it trusts nothing of the
/// answer, neither the numbers nor the bytes.
/// </summary>
public static class RenditionCheck
{
    /// <summary>
    /// Whether the renditions are those of a kind of image: two still AVIF pictures (<see cref="AvifFile"/>) of the size
    /// the answer names, no larger than the kind allows and within its bytes (<see cref="ImagePreset.HardLimit"/>).
    /// </summary>
    /// <param name="kind">What the image is for.</param>
    /// <param name="image">The renditions.</param>
    /// <returns>Whether they may be kept.</returns>
    public static bool Passes(ImageKind kind, EncodedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var preset = ImagePreset.Of(kind);
        return image.Main.Length <= preset.HardLimit
            && image.Thumbnail.Length <= preset.HardLimit
            && AvifFile.TryReadSize(image.Main, out var width, out var height)
            && (width, height) == (image.Width, image.Height)
            && Math.Max(width, height) <= preset.MainSize
            && AvifFile.TryReadSize(image.Thumbnail, out width, out height)
            && Math.Max(width, height) <= preset.ThumbnailSize;
    }
}

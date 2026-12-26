using NetVips;

namespace ODC.Processing.Core.Images;

/// <summary>
/// Prepares an image for the recognition of its words: upright, grey, without metadata and no larger than a page needs. The
/// program that recognizes never sees the upload itself, only the pixels libvips decoded of an accepted format.
/// </summary>
public static class ScanImage
{
    /// <summary>
    /// Writes the prepared image as a PNG file.
    /// </summary>
    /// <param name="data">The upload.</param>
    /// <param name="path">Where it goes.</param>
    /// <param name="longestSide">The most pixels of its longer side.</param>
    /// <returns><see cref="ImageVerdict.Encoded"/>, or why the upload is refused.</returns>
    public static ImageVerdict Write(byte[] data, string path, int longestSide)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ImageEncoder.Restrict();
        try
        {
            if (ImageEncoder.RefusalOf(data) is { } refusal)
            {
                return refusal;
            }

            using var upright = Image.ThumbnailBuffer(data, longestSide, height: longestSide, size: Enums.Size.Down);
            using var colour = upright.Colourspace(Enums.Interpretation.Srgb);

            // What is transparent is paper: without this it would become black.
            using var opaque = colour.HasAlpha() ? colour.Flatten(background: [255]) : colour.Copy();
            using var grey = opaque.Colourspace(Enums.Interpretation.Bw);
            using var bytes = grey.Cast(Enums.BandFormat.Uchar);
            bytes.Pngsave(path, compression: 1, keep: Enums.ForeignKeep.None);
            return ImageVerdict.Encoded;
        }
        catch (VipsException)
        {
            return ImageVerdict.NotAnImage;
        }
    }
}

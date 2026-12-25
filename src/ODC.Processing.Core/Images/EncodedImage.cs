namespace ODC.Processing.Core.Images;

/// <summary>
/// The AVIF renditions of an image.
/// </summary>
/// <param name="Main">The main rendition.</param>
/// <param name="Thumbnail">The small rendition.</param>
/// <param name="Width">The width of the main rendition.</param>
/// <param name="Height">The height of the main rendition.</param>
public sealed record EncodedImage(byte[] Main, byte[] Thumbnail, int Width, int Height);

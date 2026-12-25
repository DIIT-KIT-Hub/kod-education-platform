namespace ODC.Processing.Core.Images;

/// <summary>
/// What became of an image.
/// </summary>
public enum ImageVerdict
{
    /// <summary>
    /// It was encoded.
    /// </summary>
    Encoded,

    /// <summary>
    /// It is no image of an accepted format, or libvips cannot read it.
    /// </summary>
    NotAnImage,

    /// <summary>
    /// It has more pixels than are decoded.
    /// </summary>
    TooManyPixels,

    /// <summary>
    /// It took longer than one image may.
    /// </summary>
    TooSlow,

    /// <summary>
    /// It got no turn in time.
    /// </summary>
    Busy,
}

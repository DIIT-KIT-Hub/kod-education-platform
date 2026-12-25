namespace ODC.Processing.Core.Images;

/// <summary>
/// The part of an image to keep, in fractions (0–1) of the width and height of the upright image.
/// </summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct ImageArea(double Left, double Top, double Width, double Height);

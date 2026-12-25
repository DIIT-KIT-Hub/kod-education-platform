namespace ODC.Processing.Core.Images;

/// <summary>
/// What became of an image, with its renditions when it was encoded.
/// </summary>
/// <param name="Verdict">What became of it.</param>
/// <param name="Image">The renditions (<see cref="ImageVerdict.Encoded"/> only).</param>
/// <param name="Reason">What libvips said of a file it could not read, for the log.</param>
public sealed record ImageOutcome(ImageVerdict Verdict, EncodedImage? Image = null, string? Reason = null);

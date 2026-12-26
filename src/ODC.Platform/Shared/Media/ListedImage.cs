namespace ODC.Platform.Shared.Media;

/// <summary>
/// A stored image as a cleanup sees it.
/// </summary>
/// <param name="Id">The image identifier.</param>
/// <param name="WrittenAt">When the first of its files found was last written.</param>
public sealed record ListedImage(Guid Id, DateTimeOffset WrittenAt);

namespace ODC.Processing.Core.Images;

/// <summary>
/// The renditions of a kind of image.
/// </summary>
/// <param name="MainSize">The longest side of the main rendition.</param>
/// <param name="ThumbnailSize">The longest side of the thumbnail.</param>
/// <param name="Square">Whether both renditions are cut to a square.</param>
/// <param name="MaxBytes">The size budget of the main rendition.</param>
public sealed record ImagePreset(int MainSize, int ThumbnailSize, bool Square, int MaxBytes)
{
    /// <summary>
    /// Square photos: 320 px for the profile page, 96 px for lists (≈ 10 KB and 2 KB).
    /// </summary>
    private static readonly ImagePreset Avatar = new(MainSize: 320, ThumbnailSize: 96, Square: true, MaxBytes: 40 * 1024);

    /// <summary>
    /// Text and gallery images: up to 1600 px within 100 KB, thumbnails for gallery tiles and cards.
    /// </summary>
    private static readonly ImagePreset News = new(MainSize: 1600, ThumbnailSize: 640, Square: false, MaxBytes: 100 * 1024);

    /// <summary>
    /// Chat photos: people zoom into screenshots and documents, so a larger size and budget; small conversation tiles.
    /// </summary>
    private static readonly ImagePreset Chat = new(MainSize: 2560, ThumbnailSize: 480, Square: false, MaxBytes: 600 * 1024);

    /// <summary>
    /// Gets the most bytes any one rendition may have: twice the budget, since the encoder keeps its last and smallest
    /// attempt even when it is a little over it, and the thumbnail is encoded once.
    /// </summary>
    public int HardLimit => MaxBytes * 2;

    /// <summary>
    /// The renditions of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The preset.</returns>
    public static ImagePreset Of(ImageKind kind) => kind switch
    {
        ImageKind.Avatar => Avatar,
        ImageKind.News => News,
        ImageKind.Chat => Chat,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind of image."),
    };
}

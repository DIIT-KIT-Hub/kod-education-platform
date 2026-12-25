using System.ComponentModel.DataAnnotations;

namespace ODC.Processing.Options;

/// <summary>
/// How many images are encoded at once (<c>Images</c>): each holds its upload and its pixels in memory.
/// </summary>
internal sealed class ImageOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Images";

    /// <summary>
    /// Gets or sets how many images of conversations and news are encoded at once.
    /// </summary>
    [Range(1, 32)]
    public int Concurrent { get; set; } = 2;

    /// <summary>
    /// Gets or sets how many profile photos are encoded at once, beside the others.
    /// </summary>
    [Range(1, 32)]
    public int ConcurrentProfilePhotos { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many more may wait in each of the two lanes; whoever comes after them is told to try again.
    /// </summary>
    [Range(0, 256)]
    public int Waiting { get; set; } = 16;
}

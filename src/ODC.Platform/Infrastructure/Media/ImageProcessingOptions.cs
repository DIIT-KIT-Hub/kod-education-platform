using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// How many uploaded images one server works on at once (section <c>Storage:Images</c>). An image is read into memory only
/// once it holds its place, so these numbers bound the memory of the uploads too (review R4-C01): at most the places times
/// the largest photo — 25 MB of a message, 15 MB of the news and of a profile —, besides what decoding takes. An image
/// that waits holds none of its content.
/// </summary>
public sealed class ImageProcessingOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Storage:Images";

    /// <summary>
    /// Gets or sets how many images of chats, requests and news a server processes at once; zero is half its processors.
    /// </summary>
    [Range(0, 256)]
    public int Concurrent { get; set; }

    /// <summary>
    /// Gets or sets how many profile photos a server processes at once, beside the other images; zero is a quarter of its
    /// processors.
    /// </summary>
    [Range(0, 256)]
    public int ConcurrentProfilePhotos { get; set; }

    /// <summary>
    /// Gets or sets how many images of one person are processed or wait for a place of the server at once (never more than
    /// the server processes); zero is half of what the server processes.
    /// </summary>
    [Range(0, 256)]
    public int PerPerson { get; set; }

    /// <summary>
    /// Gets or sets how many more images of one person wait in a line of their own; one beyond it is refused at once (503
    /// <c>image_busy</c>).
    /// </summary>
    [Range(0, 100)]
    public int WaitingPerPerson { get; set; } = 4;

    /// <summary>
    /// The images of chats, requests and news this server processes at once.
    /// </summary>
    /// <returns>The number, at least one.</returns>
    public int ImagePlaces() => Concurrent > 0 ? Concurrent : Math.Max(1, Environment.ProcessorCount / 2);

    /// <summary>
    /// The profile photos this server processes at once.
    /// </summary>
    /// <returns>The number, at least one.</returns>
    public int ProfilePhotoPlaces() => ConcurrentProfilePhotos > 0 ? ConcurrentProfilePhotos : Math.Max(1, Environment.ProcessorCount / 4);

    /// <summary>
    /// The images one person has in the hands of the server at once.
    /// </summary>
    /// <returns>The number, at least one and at most <see cref="ImagePlaces"/>.</returns>
    public int PersonPlaces() => PerPerson > 0 ? Math.Min(PerPerson, ImagePlaces()) : Math.Max(1, ImagePlaces() / 2);
}

using System.Collections.Frozen;
using Microsoft.Extensions.Options;
using NetVips;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Converts photos to AVIF with libvips (NetVips). Only the loaders of common photo formats are allowed; the image is
/// decoded with shrink-on-load, turned upright by its EXIF orientation, converted to sRGB and saved without metadata.
/// The quality is lowered (and then the size) until the main rendition fits the budget of its purpose, in at most
/// <see cref="MaxEncodes"/> encodings. Semaphores bound how many images are encoded at once — profile photos have a queue
/// of their own, so a burst of chat and news images never holds up the setup of an account — and an image that waits
/// longer than <see cref="QueueWait"/> for its turn or works longer than <see cref="Deadline"/> is refused
/// (<see cref="ImageProcessingException"/>); the deadline is checked between the steps of the work. An upload is read once
/// it has its turn, straight into one buffer of its length, so the semaphores bound the memory of the uploads as well as
/// the work (review R4-C01).
/// </summary>
internal sealed partial class VipsImageProcessor : IImageProcessor, IDisposable
{
    /// <summary>
    /// The largest JPEG or WebP (pixels): both are decoded with shrink-on-load, so a large photo costs little more than
    /// the rendition it becomes.
    /// </summary>
    private const long MaxShrinkablePixels = 50_000_000;

    /// <summary>
    /// The largest image of the other formats (PNG, GIF, HEIF/AVIF, pixels): they are decoded in full before resizing,
    /// so their size is what the server pays for (a guard against decompression bombs as well).
    /// </summary>
    private const long MaxDecodedPixels = 25_000_000;

    /// <summary>
    /// The most AVIF encodings of the main rendition (quality steps and smaller sizes together).
    /// </summary>
    private const int MaxEncodes = 8;

    /// <summary>
    /// The quality steps tried at each size.
    /// </summary>
    private static readonly int[] Qualities = [60, 45, 30];

    /// <summary>
    /// How long one image may work.
    /// </summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long an image waits for its turn before the server answers "busy".
    /// </summary>
    private static readonly TimeSpan QueueWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The loaders that decode with shrink-on-load.
    /// </summary>
    private static readonly FrozenSet<string> ShrinkableLoaders = FrozenSet.Create(StringComparer.Ordinal, "VipsForeignLoadJpegBuffer", "VipsForeignLoadWebpBuffer");

    /// <summary>
    /// The libvips loader classes of the accepted formats (<see cref="Image.FindLoadBuffer(byte[])"/> returns class names);
    /// PNG and GIF have two possible implementations depending on the libvips build.
    /// </summary>
    private static readonly FrozenSet<string> AllowedLoaders = FrozenSet.Create(
        StringComparer.Ordinal,
        "VipsForeignLoadJpegBuffer",
        "VipsForeignLoadPngBuffer",
        "VipsForeignLoadSpngBuffer",
        "VipsForeignLoadWebpBuffer",
        "VipsForeignLoadHeifBuffer",
        "VipsForeignLoadNsgifBuffer",
        "VipsForeignLoadGifBuffer");

    /// <summary>
    /// The renditions of each purpose.
    /// </summary>
    private static readonly FrozenDictionary<MediaPurpose, Preset> Presets = new Dictionary<MediaPurpose, Preset>
    {
        // Square photos: 320 px for the profile page, 96 px for lists (≈ 10 KB and 2 KB).
        [MediaPurpose.Avatar] = new(MainSize: 320, ThumbnailSize: 96, Square: true, MaxBytes: 40 * 1024),

        // Text and gallery images: up to 1600 px within 100 KB, thumbnails for gallery tiles and cards.
        [MediaPurpose.News] = new(MainSize: 1600, ThumbnailSize: 640, Square: false, MaxBytes: 100 * 1024),

        // Chat photos: people zoom into screenshots and documents, so a larger size and budget; small conversation tiles.
        [MediaPurpose.Chat] = new(MainSize: 2560, ThumbnailSize: 480, Square: false, MaxBytes: 600 * 1024),
    }.ToFrozenDictionary();

    /// <summary>
    /// Limits concurrent encodings of news and chat images.
    /// </summary>
    private readonly SemaphoreSlim _gate;

    /// <summary>
    /// Limits concurrent encodings of profile photos (small and needed to finish the setup of an account).
    /// </summary>
    private readonly SemaphoreSlim _photoGate;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<VipsImageProcessor> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="VipsImageProcessor"/> class.
    /// </summary>
    /// <param name="options">How many images are processed at once.</param>
    /// <param name="logger">The logger.</param>
    public VipsImageProcessor(IOptions<ImageProcessingOptions> options, ILogger<VipsImageProcessor> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger;
        _gate = new SemaphoreSlim(options.Value.ImagePlaces());
        _photoGate = new SemaphoreSlim(options.Value.ProfilePhotoPlaces());

        // Loaders libvips marks as untrusted (e.g. through ImageMagick) are never used for uploads.
        global::NetVips.NetVips.BlockUntrusted = true;

        // Uploads are never processed twice: the operation cache would only hold memory.
        Cache.Max = 0;
        Cache.MaxMem = 0;
        Cache.MaxFiles = 0;
    }

    /// <inheritdoc />
    public async Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var gate = purpose == MediaPurpose.Avatar ? _photoGate : _gate;
        if (!await gate.WaitAsync(QueueWait, cancellationToken))
        {
            LogBusy(purpose);
            throw new ImageProcessingException("The image queue is full.") { Busy = true };
        }

        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(Deadline);
            try
            {
                if (await ReadAsync(source, length, deadline.Token) is not { } data)
                {
                    return null;
                }

                return await Task.Run(() => Process(data, Presets[purpose], crop, deadline.Token), deadline.Token);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogTooSlow(purpose);
                throw new ImageProcessingException("The image took longer than its deadline.", exception);
            }
        }
        catch (VipsException exception)
        {
            LogRejected(exception.Message);
            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _gate.Dispose();
        _photoGate.Dispose();
    }

    /// <summary>
    /// Reads an upload once, into a buffer of its length.
    /// </summary>
    /// <param name="source">The upload.</param>
    /// <param name="length">Its length.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes, or <see langword="null"/> when it is empty or not as long as it was said to be.</returns>
    private static async Task<byte[]?> ReadAsync(Stream source, long length, CancellationToken cancellationToken)
    {
        if (length <= 0 || length > Array.MaxLength)
        {
            return null;
        }

        var data = new byte[length];
        if (await source.ReadAtLeastAsync(data, data.Length, throwOnEndOfStream: false, cancellationToken) < data.Length)
        {
            return null;
        }

        return await source.ReadAsync(new byte[1], cancellationToken) == 0 ? data : null;
    }

    /// <summary>
    /// Produces the renditions.
    /// </summary>
    /// <param name="data">The uploaded file.</param>
    /// <param name="preset">The renditions to produce.</param>
    /// <param name="crop">The part chosen by the user.</param>
    /// <param name="deadline">Cancelled when the image took too long (checked between the steps).</param>
    /// <returns>The renditions, or <see langword="null"/> when the file is not an accepted image.</returns>
    /// <exception cref="ImageProcessingException">The image has too many pixels.</exception>
    private static ProcessedImage? Process(byte[] data, Preset preset, ImageCrop? crop, CancellationToken deadline)
    {
        var loader = Image.FindLoadBuffer(data);
        if (loader is null || !AllowedLoaders.Contains(loader))
        {
            return null;
        }

        using (var header = Image.NewFromBuffer(data, access: Enums.Access.Sequential))
        {
            if ((long)header.Width * header.Height > (ShrinkableLoaders.Contains(loader) ? MaxShrinkablePixels : MaxDecodedPixels))
            {
                // Not "no image": the person can shrink it, and nobody may keep it as it is (review R3-C05).
                throw new ImageProcessingException("The image has too many pixels.");
            }
        }

        deadline.ThrowIfCancellationRequested();

        // A crop is applied to an upright working copy; without one, shrink-on-load gives the main rendition directly.
        using var main = crop is { } area ? Crop(data, area, preset) : Fit(Image.ThumbnailBuffer(data, preset.MainSize, height: preset.MainSize, size: Enums.Size.Down, crop: preset.Square ? Enums.Interesting.Centre : null));
        deadline.ThrowIfCancellationRequested();
        using var thumbnailSource = main.ThumbnailImage(preset.ThumbnailSize, height: preset.ThumbnailSize, size: Enums.Size.Down, crop: preset.Square ? Enums.Interesting.Centre : null);
        var (bytes, width, height) = EncodeWithinBudget(main, preset.MaxBytes, deadline);
        deadline.ThrowIfCancellationRequested();
        var thumbnail = thumbnailSource.HeifsaveBuffer(q: 50, compression: Enums.ForeignHeifCompression.Av1, effort: 3, keep: Enums.ForeignKeep.None);
        return new ProcessedImage(bytes, thumbnail, width, height);
    }

    /// <summary>
    /// Cuts the chosen part out of an upright copy and resizes it.
    /// </summary>
    /// <param name="data">The uploaded file.</param>
    /// <param name="area">The part in fractions of the upright image.</param>
    /// <param name="preset">The renditions to produce.</param>
    /// <returns>The resized part in memory.</returns>
    private static Image Crop(byte[] data, ImageCrop area, Preset preset)
    {
        // Shrink-on-load to a working size that still leaves the chosen part sharp enough for the main rendition.
        var working = preset.MainSize * 4;
        using var upright = Image.ThumbnailBuffer(data, working, height: working, size: Enums.Size.Down);
        var left = (int)Math.Clamp(Math.Round(area.Left * upright.Width), 0, upright.Width - 1);
        var top = (int)Math.Clamp(Math.Round(area.Top * upright.Height), 0, upright.Height - 1);
        var width = (int)Math.Clamp(Math.Round(area.Width * upright.Width), 1, upright.Width - left);
        var height = (int)Math.Clamp(Math.Round(area.Height * upright.Height), 1, upright.Height - top);
        using var part = upright.ExtractArea(left, top, width, height);
        using var resized = part.ThumbnailImage(preset.MainSize, height: preset.MainSize, size: Enums.Size.Down, crop: preset.Square ? Enums.Interesting.Centre : null);
        return Fit(resized.Copy());
    }

    /// <summary>
    /// Converts an image to 8-bit sRGB in memory, so it can be encoded several times.
    /// </summary>
    /// <param name="image">The image (disposed).</param>
    /// <returns>The converted image.</returns>
    private static Image Fit(Image image)
    {
        using (image)
        {
            using var srgb = image.Interpretation is Enums.Interpretation.Srgb or Enums.Interpretation.Bw ? image.Copy() : image.Colourspace(Enums.Interpretation.Srgb);
            using var bytes = srgb.Format == Enums.BandFormat.Uchar ? srgb.Copy() : srgb.Cast(Enums.BandFormat.Uchar);
            return bytes.CopyMemory();
        }
    }

    /// <summary>
    /// Encodes the main rendition, lowering the quality and then the dimensions until it fits the budget; after
    /// <see cref="MaxEncodes"/> encodings the last (smallest) one is kept even if it is a little over the budget.
    /// </summary>
    /// <param name="image">The image in memory.</param>
    /// <param name="maxBytes">The size budget.</param>
    /// <param name="deadline">Cancelled when the image took too long.</param>
    /// <returns>The AVIF bytes and their dimensions.</returns>
    private static (byte[] Bytes, int Width, int Height) EncodeWithinBudget(Image image, int maxBytes, CancellationToken deadline)
    {
        var current = image;
        var encodes = 0;
        try
        {
            while (true)
            {
                byte[] bytes = [];
                foreach (var quality in Qualities)
                {
                    deadline.ThrowIfCancellationRequested();
                    bytes = current.HeifsaveBuffer(q: quality, compression: Enums.ForeignHeifCompression.Av1, effort: 3, keep: Enums.ForeignKeep.None);
                    encodes++;
                    if (bytes.Length <= maxBytes || encodes >= MaxEncodes)
                    {
                        return (bytes, current.Width, current.Height);
                    }
                }

                // Still too large at the lowest acceptable quality: fewer pixels.
                if (Math.Max(current.Width, current.Height) <= 320)
                {
                    return (bytes, current.Width, current.Height);
                }

                var smaller = current.Resize(0.7).CopyMemory();
                if (!ReferenceEquals(current, image))
                {
                    current.Dispose();
                }

                current = smaller;
            }
        }
        finally
        {
            if (!ReferenceEquals(current, image))
            {
                current.Dispose();
            }
        }
    }

    /// <summary>
    /// Logs a file that libvips could not process.
    /// </summary>
    /// <param name="reason">The libvips error.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "An uploaded image was rejected: {Reason}")]
    private partial void LogRejected(string reason);

    /// <summary>
    /// Logs an image that waited too long for its turn.
    /// </summary>
    /// <param name="purpose">What the image was for.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The image queue stayed full; a {Purpose} image was refused")]
    private partial void LogBusy(MediaPurpose purpose);

    /// <summary>
    /// Logs an image that took longer than its deadline.
    /// </summary>
    /// <param name="purpose">What the image was for.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A {Purpose} image took longer than its deadline and was refused")]
    private partial void LogTooSlow(MediaPurpose purpose);

    /// <summary>
    /// The renditions of a purpose.
    /// </summary>
    /// <param name="MainSize">The longest side of the main rendition.</param>
    /// <param name="ThumbnailSize">The longest side of the thumbnail.</param>
    /// <param name="Square">Whether both renditions are cut to a square.</param>
    /// <param name="MaxBytes">The size budget of the main rendition.</param>
    private sealed record Preset(int MainSize, int ThumbnailSize, bool Square, int MaxBytes);
}

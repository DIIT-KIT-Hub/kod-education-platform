using System.Collections.Frozen;
using NetVips;
using ODC.Processing.Core.Lanes;

namespace ODC.Processing.Core.Images;

/// <summary>
/// Converts photos to AVIF with libvips (NetVips). Only the loaders of common photo formats are allowed; the image is
/// decoded with shrink-on-load, turned upright by its EXIF orientation, converted to sRGB and saved without metadata.
/// The quality is lowered (and then the size) until the main rendition fits the budget of its purpose, in at most
/// <see cref="MaxEncodes"/> encodings. Lanes bound how many images are encoded at once — profile photos have one of their
/// own, so a burst of chat and news images never holds up the setup of an account — and an image that gets no turn or works
/// longer than <see cref="Deadline"/> is refused; the deadline is checked between the steps of the work. An upload is read
/// once it has its turn, straight into one buffer of its length, so the lanes bound the memory of the uploads as well as
/// the work (review R4-C01).
/// </summary>
public sealed class ImageEncoder : IDisposable
{
    /// <summary>
    /// The largest JPEG or WebP (pixels) that is decoded with shrink-on-load (<see cref="ShrinkOnLoad"/>), so a large photo
    /// costs little more than the rendition it becomes. 64 million takes the whole frame of a phone's 50-megapixel sensor (8192 × 6144 is
    /// 50 331 648 pixels, which a limit of 50 million refused: review R4-D04) and of a 61-megapixel camera.
    /// </summary>
    private const long MaxShrinkablePixels = 64_000_000;

    /// <summary>
    /// The largest other image (PNG, GIF, HEIF/AVIF, a progressive JPEG, a lossless or animated WebP; pixels): they are
    /// decoded in full before resizing, so their size is what the server pays for (a guard against decompression bombs as well).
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
    /// The lane of the news and chat images.
    /// </summary>
    private readonly WorkLane _images;

    /// <summary>
    /// The lane of the profile photos (small and needed to finish the setup of an account).
    /// </summary>
    private readonly WorkLane _photos;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImageEncoder"/> class.
    /// </summary>
    /// <param name="images">The lane of the news and chat images (disposed of with the encoder).</param>
    /// <param name="photos">The lane of the profile photos (disposed of with the encoder).</param>
    public ImageEncoder(WorkLane images, WorkLane photos)
    {
        _images = images;
        _photos = photos;

        Restrict();
    }

    /// <summary>
    /// Gets how long an image waits for its turn before the answer is "busy".
    /// </summary>
    public static TimeSpan QueueWait => TimeSpan.FromSeconds(30);

    /// <summary>
    /// Encodes the renditions of an image once it has its turn.
    /// </summary>
    /// <param name="source">The upload, at its start (owned by the caller, not read before the turn).</param>
    /// <param name="length">Its length in bytes, already checked against a limit.</param>
    /// <param name="kind">What it is for.</param>
    /// <param name="area">The part to keep, or <see langword="null"/> for all of it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What became of it.</returns>
    public async Task<ImageOutcome> EncodeAsync(Stream source, long length, ImageKind kind, ImageArea? area, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var preset = ImagePreset.Of(kind);
        using var turn = await (kind == ImageKind.Avatar ? _photos : _images).EnterAsync(cancellationToken);
        if (turn is null)
        {
            return new ImageOutcome(ImageVerdict.Busy);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Deadline);
        try
        {
            return await ReadAsync(source, length, deadline.Token) is { } data
                ? await Task.Run(() => Process(data, preset, area, deadline.Token), deadline.Token)
                : new ImageOutcome(ImageVerdict.NotAnImage);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ImageOutcome(ImageVerdict.TooSlow);
        }
        catch (VipsException exception)
        {
            return new ImageOutcome(ImageVerdict.NotAnImage, Reason: exception.Message);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _images.Dispose();
        _photos.Dispose();
    }

    /// <summary>
    /// Holds libvips to what uploads need; asked before the first of them, whoever reads it.
    /// </summary>
    internal static void Restrict()
    {
        // Loaders libvips marks as untrusted (e.g. through ImageMagick) are never used for uploads.
        global::NetVips.NetVips.BlockUntrusted = true;

        // Uploads are never processed twice: the operation cache would only hold memory.
        Cache.Max = 0;
        Cache.MaxMem = 0;
        Cache.MaxFiles = 0;
    }

    /// <summary>
    /// Judges an upload by its header, before anything of it is decoded.
    /// </summary>
    /// <param name="data">The upload.</param>
    /// <returns>Why it is refused, or <see langword="null"/> when it may be decoded.</returns>
    internal static ImageVerdict? RefusalOf(byte[] data)
    {
        var loader = Image.FindLoadBuffer(data);
        if (loader is null || !AllowedLoaders.Contains(loader))
        {
            return ImageVerdict.NotAnImage;
        }

        // Too many pixels is not "no image": the person can shrink it, and nobody may keep it as it is (review R3-C05).
        using var header = Image.NewFromBuffer(data, access: Enums.Access.Sequential);
        var isShrunk = loader switch
        {
            "VipsForeignLoadJpegBuffer" => ShrinkOnLoad.AppliesToJpeg(data),
            "VipsForeignLoadWebpBuffer" => ShrinkOnLoad.AppliesToWebp(data),
            _ => false,
        };
        return (long)header.Width * header.Height > (isShrunk ? MaxShrinkablePixels : MaxDecodedPixels) ? ImageVerdict.TooManyPixels : null;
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
    /// <returns>What became of the image.</returns>
    private static ImageOutcome Process(byte[] data, ImagePreset preset, ImageArea? crop, CancellationToken deadline)
    {
        if (RefusalOf(data) is { } refusal)
        {
            return new ImageOutcome(refusal);
        }

        deadline.ThrowIfCancellationRequested();

        // A crop is applied to an upright working copy; without one, shrink-on-load gives the main rendition directly.
        using var main = crop is { } area ? Crop(data, area, preset) : Fit(Image.ThumbnailBuffer(data, preset.MainSize, height: preset.MainSize, size: Enums.Size.Down, crop: preset.Square ? Enums.Interesting.Centre : null));
        deadline.ThrowIfCancellationRequested();
        using var thumbnailSource = main.ThumbnailImage(preset.ThumbnailSize, height: preset.ThumbnailSize, size: Enums.Size.Down, crop: preset.Square ? Enums.Interesting.Centre : null);
        var (bytes, width, height) = EncodeWithinBudget(main, preset.MaxBytes, deadline);
        deadline.ThrowIfCancellationRequested();
        var thumbnail = thumbnailSource.HeifsaveBuffer(q: 50, compression: Enums.ForeignHeifCompression.Av1, effort: 3, keep: Enums.ForeignKeep.None);
        return new ImageOutcome(ImageVerdict.Encoded, new EncodedImage(bytes, thumbnail, width, height));
    }

    /// <summary>
    /// Cuts the chosen part out of an upright copy and resizes it.
    /// </summary>
    /// <param name="data">The uploaded file.</param>
    /// <param name="area">The part in fractions of the upright image.</param>
    /// <param name="preset">The renditions to produce.</param>
    /// <returns>The resized part in memory.</returns>
    private static Image Crop(byte[] data, ImageArea area, ImagePreset preset)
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
}

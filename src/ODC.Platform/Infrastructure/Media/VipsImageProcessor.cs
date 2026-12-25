using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Lanes;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Converts photos to AVIF in this process (<see cref="ImageEncoder"/>): the processor of a cabinet without a processing
/// service (<c>Processing:Url</c>). The lanes hold as many images as the settings say; an image that waits longer than
/// <see cref="ImageEncoder.QueueWait"/> for its turn, has too many pixels or works too long is refused
/// (<see cref="ImageProcessingException"/>).
/// </summary>
internal sealed partial class VipsImageProcessor : IImageProcessor, IDisposable
{
    /// <summary>
    /// The encoder.
    /// </summary>
    private readonly ImageEncoder _encoder;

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

        // The line is not limited here: FairImageProcessor in front of it bounds what each person has waiting.
        _encoder = new ImageEncoder(
            new WorkLane(options.Value.ImagePlaces(), int.MaxValue, ImageEncoder.QueueWait),
            new WorkLane(options.Value.ProfilePhotoPlaces(), int.MaxValue, ImageEncoder.QueueWait));
    }

    /// <inheritdoc />
    public async Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
    {
        var outcome = await _encoder.EncodeAsync(source, length, ImageKinds.Of(purpose), ImageKinds.AreaOf(crop), cancellationToken);
        switch (outcome.Verdict)
        {
            case ImageVerdict.Busy:
                LogBusy(purpose);
                throw new ImageProcessingException("The image queue is full.") { Busy = true };
            case ImageVerdict.TooSlow:
                LogTooSlow(purpose);
                throw new ImageProcessingException("The image took longer than its deadline.");
            case ImageVerdict.TooManyPixels:
                // Not "no image": the person can shrink it, and nobody may keep it as it is (review R3-C05).
                throw new ImageProcessingException("The image has too many pixels.");
        }

        if (outcome.Reason is { } reason)
        {
            LogRejected(reason);
        }

        return outcome.Image is { } image ? new ProcessedImage(image.Main, image.Thumbnail, image.Width, image.Height) : null;
    }

    /// <inheritdoc />
    public void Dispose() => _encoder.Dispose();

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
}

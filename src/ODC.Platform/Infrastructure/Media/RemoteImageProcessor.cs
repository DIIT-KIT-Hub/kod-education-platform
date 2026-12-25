using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Protocol;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Has the processing service encode the images (<c>Processing:Url</c>). libvips is never loaded into this process then, not
/// even to look at the answer: a strict reader of AVIF's boxes decides whether the renditions may be kept
/// (<see cref="RenditionCheck"/>), and an answer it refuses counts as a service that does not work.
/// </summary>
/// <param name="client">The client of the service.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RemoteImageProcessor(ProcessingClient client, ILogger<RemoteImageProcessor> logger) : IImageProcessor
{
    /// <inheritdoc />
    public async Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (length <= 0)
        {
            return null;
        }

        if (length > ProcessingLimits.MaxImageBytes)
        {
            throw new ImageProcessingException("The image is larger than the processing service takes.");
        }

        var kind = ImageKinds.Of(purpose);
        var headers = new List<KeyValuePair<string, string>> { new(ProcessingHeaders.ImageKind, ImageRequest.NameOf(kind)) };
        if (ImageKinds.AreaOf(crop) is { } area)
        {
            headers.Add(new(ProcessingHeaders.ImageArea, ImageRequest.Format(area)));
        }

        var answer = await client.SendAsync(ProcessingRoutes.Images, source, length, ProcessingLimits.MaxRenditionBytes(kind), headers, cancellationToken);
        switch (answer.Result)
        {
            case ProcessingResult.Done when answer.Content is { } content && RenditionFrame.Read(content) is { } image && RenditionCheck.Passes(kind, image):
                return new ProcessedImage(image.Main, image.Thumbnail, image.Width, image.Height);
            case ProcessingResult.NotAnImage:
                return null;
            case ProcessingResult.TooComplex:
                throw new ImageProcessingException("The image has too many pixels or took longer than its deadline.");
            case ProcessingResult.Busy:
                LogBusy(purpose);
                throw new ImageProcessingException("The image queue of the processing service is full.") { Busy = true };
            case ProcessingResult.Done:
                LogRefused(purpose);
                break;
        }

        throw new ImageProcessingException("The processing service did not encode the image.") { Unavailable = true };
    }

    /// <summary>
    /// Logs a full queue of the service.
    /// </summary>
    /// <param name="purpose">What the image was for.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The image queue of the processing service stayed full; a {Purpose} image was refused")]
    private partial void LogBusy(MediaPurpose purpose);

    /// <summary>
    /// Logs renditions that may not be kept: a service that sends them is broken or not in our hands any more.
    /// </summary>
    /// <param name="purpose">What the image was for.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The processing service answered a {Purpose} image with something that is no AVIF rendition of it; it was refused")]
    private partial void LogRefused(MediaPurpose purpose);
}

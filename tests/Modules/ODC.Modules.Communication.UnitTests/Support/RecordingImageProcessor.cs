using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;

namespace ODC.Modules.Communication.UnitTests.Support;

/// <summary>
/// An image processor that records what it was handed and answers what a test tells it, without reading the upload.
/// </summary>
/// <param name="answer">Its answer: an image, <see langword="null"/> for no image, or an exception.</param>
internal sealed class RecordingImageProcessor(Func<ProcessedImage?> answer) : IImageProcessor
{
    /// <summary>
    /// Gets the uploads as they were handed over: the stream, where it stood and the length it was said to have.
    /// </summary>
    public List<(Stream Source, long Position, long Length)> Received { get; } = [];

    /// <inheritdoc />
    public Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        Received.Add((source, source.Position, length));
        return Task.FromResult(answer());
    }
}

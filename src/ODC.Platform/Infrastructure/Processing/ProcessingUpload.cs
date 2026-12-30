using System.Buffers;
using System.Net;
using System.Net.Http.Headers;

namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// The body of a request to the processing service: exactly as many bytes of the caller's stream as were declared, read
/// only as fast as the service takes them. The stream stays the caller's.
/// </summary>
internal sealed class ProcessingUpload : HttpContent
{
    /// <summary>
    /// How much is read at a time.
    /// </summary>
    private const int BufferSize = 64 * 1024;

    /// <summary>
    /// The upload.
    /// </summary>
    private readonly Stream _source;

    /// <summary>
    /// Its declared length.
    /// </summary>
    private readonly long _length;

    /// <summary>
    /// Whether the stream was given away: it cannot be read a second time.
    /// </summary>
    private bool _isSent;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProcessingUpload"/> class.
    /// </summary>
    /// <param name="source">The upload, at its start.</param>
    /// <param name="length">How long it is said to be.</param>
    public ProcessingUpload(Stream source, long length)
    {
        _source = source;
        _length = length;
        Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
    }

    /// <summary>
    /// Gets a value indicating whether the stream turned out shorter or longer than declared.
    /// </summary>
    public bool IsOfAnotherLength { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the whole of it was handed over.
    /// </summary>
    public bool IsWhole { get; private set; }

    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => CopyAsync(stream, CancellationToken.None);

    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) => CopyAsync(stream, cancellationToken);

    /// <inheritdoc />
    protected override bool TryComputeLength(out long length)
    {
        length = _length;
        return true;
    }

    /// <summary>
    /// Copies the upload. The end of the stream is looked for before the last part goes out, so the service never gets the
    /// whole of an upload that is longer than declared.
    /// </summary>
    /// <param name="target">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CopyAsync(Stream target, CancellationToken cancellationToken)
    {
        if (_isSent)
        {
            throw new IOException("The upload was sent already.");
        }

        _isSent = true;
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            for (var left = _length; left > 0;)
            {
                var read = await _source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(left, BufferSize)), cancellationToken);
                left -= read;
                if (read == 0 || (left == 0 && await _source.ReadAsync(new byte[1], cancellationToken) != 0))
                {
                    IsOfAnotherLength = true;
                    throw new IOException("The upload is not as long as it was said to be.");
                }

                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            IsWhole = true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }
}

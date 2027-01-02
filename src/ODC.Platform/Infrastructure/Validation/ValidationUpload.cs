using System.Net;
using System.Net.Http.Headers;

namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// The body of a request to the European validation service: the signed file and, right after it, its original. Both stay where
/// they are in memory.
/// </summary>
internal sealed class ValidationUpload : HttpContent
{
    /// <summary>
    /// The signed file.
    /// </summary>
    private readonly ReadOnlyMemory<byte> _signed;

    /// <summary>
    /// Its original, or nothing.
    /// </summary>
    private readonly ReadOnlyMemory<byte> _original;

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationUpload"/> class.
    /// </summary>
    /// <param name="signed">The signed file.</param>
    /// <param name="original">Its original, or nothing.</param>
    public ValidationUpload(ReadOnlyMemory<byte> signed, ReadOnlyMemory<byte> original)
    {
        _signed = signed;
        _original = original;
        Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
    }

    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => WriteAsync(stream, CancellationToken.None);

    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) => WriteAsync(stream, cancellationToken);

    /// <inheritdoc />
    protected override bool TryComputeLength(out long length)
    {
        length = (long)_signed.Length + _original.Length;
        return true;
    }

    /// <summary>
    /// Writes both files.
    /// </summary>
    /// <param name="target">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task WriteAsync(Stream target, CancellationToken cancellationToken)
    {
        await target.WriteAsync(_signed, cancellationToken);
        await target.WriteAsync(_original, cancellationToken);
    }
}

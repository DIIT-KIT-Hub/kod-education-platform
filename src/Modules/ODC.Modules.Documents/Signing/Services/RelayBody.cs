using System.Net;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A request's body the relay read and decoded, kept in blocks until it is sent to the provider (review R4-Z01). Each
/// block after the first is taken from the memory all bodies of the server share (<see cref="RelayLane.Place.TryHold"/>)
/// before it exists; the first is free, so the usual message of a few kilobytes — a certificate's status, a time stamp —
/// is read whatever the large ones hold. The blocks never grow by copying, so a body takes what it needs and no more.
/// </summary>
/// <param name="place">The request's place in the lane; it gives the memory back.</param>
internal sealed class RelayBody(RelayLane.Place place) : HttpContent
{
    /// <summary>
    /// The size of a block.
    /// </summary>
    internal const int BlockSize = 48 * 1024;

    /// <summary>
    /// The blocks, all full but the last.
    /// </summary>
    private readonly List<byte[]> _blocks = [];

    /// <summary>
    /// How many bytes they hold.
    /// </summary>
    private int _length;

    /// <summary>
    /// Adds decoded bytes.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns><see langword="false"/> when the server's memory for bodies is taken.</returns>
    public bool TryAppend(ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            var used = _length % BlockSize;
            if (used == 0)
            {
                if (_blocks.Count > 0 && !place.TryHold(BlockSize))
                {
                    return false;
                }

                _blocks.Add(new byte[BlockSize]);
            }

            var part = bytes[..Math.Min(bytes.Length, BlockSize - used)];
            part.CopyTo(_blocks[^1].AsSpan(used));
            _length += part.Length;
            bytes = bytes[part.Length..];
        }

        return true;
    }

    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        => SerializeToStreamAsync(stream, context, CancellationToken.None);

    /// <inheritdoc />
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var left = _length;
        foreach (var block in _blocks)
        {
            var part = Math.Min(left, BlockSize);
            await stream.WriteAsync(block.AsMemory(0, part), cancellationToken);
            left -= part;
        }
    }

    /// <inheritdoc />
    protected override bool TryComputeLength(out long length)
    {
        length = _length;
        return true;
    }
}

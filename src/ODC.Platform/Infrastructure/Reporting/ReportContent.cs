namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A file on its way: written once from its beginning to its end, then read from any place. The first
/// <see cref="KeptBlocks"/> blocks stay in the memory; a larger file is on the disk, encrypted (<see cref="ReportSpool"/>).
/// </summary>
/// <param name="open">Makes a spool.</param>
internal sealed class ReportContent(Func<ReportSpool> open) : Stream
{
    /// <summary>
    /// The size of a block.
    /// </summary>
    internal const int BlockSize = 256 * 1024;

    /// <summary>
    /// How many blocks stay in the memory: 8 MB.
    /// </summary>
    internal const int KeptBlocks = 32;

    /// <summary>
    /// The full blocks of a small file.
    /// </summary>
    private readonly List<byte[]> _kept = [];

    /// <summary>
    /// The block being filled, or the one read last.
    /// </summary>
    private byte[] _block = new byte[BlockSize];

    /// <summary>
    /// How much of the block is filled.
    /// </summary>
    private int _filled;

    /// <summary>
    /// The number of the block read last.
    /// </summary>
    private int _current = -1;

    /// <summary>
    /// The blocks of a large file.
    /// </summary>
    private ReportSpool? _spool;

    /// <summary>
    /// The size of the file.
    /// </summary>
    private long _length;

    /// <summary>
    /// The place it is read from.
    /// </summary>
    private long _position;

    /// <summary>
    /// Whether it is whole.
    /// </summary>
    private bool _isWhole;

    /// <inheritdoc />
    public override bool CanRead => _isWhole;

    /// <inheritdoc />
    public override bool CanSeek => _isWhole;

    /// <inheritdoc />
    public override bool CanWrite => !_isWhole;

    /// <inheritdoc />
    public override long Length => _isWhole ? _length : throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => _isWhole ? _position : throw new NotSupportedException();
        set => Seek(value, SeekOrigin.Begin);
    }

    /// <summary>
    /// Gets a value indicating whether the file went to the disk.
    /// </summary>
    internal bool IsSpooled => _spool is not null;

    /// <summary>
    /// Ends the writing: from now on the file is read, from its beginning.
    /// </summary>
    public void Complete()
    {
        if (_isWhole)
        {
            return;
        }

        if (_filled > 0)
        {
            Keep(_block.AsSpan(0, _filled).ToArray());
        }

        _isWhole = true;
        _block = [];
        _filled = 0;
    }

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_isWhole)
        {
            throw new NotSupportedException();
        }

        _length += buffer.Length;
        while (!buffer.IsEmpty)
        {
            var part = Math.Min(buffer.Length, BlockSize - _filled);
            buffer[..part].CopyTo(_block.AsSpan(_filled));
            _filled += part;
            buffer = buffer[part..];
            if (_filled == BlockSize)
            {
                Keep(_block);
                _block = new byte[BlockSize];
                _filled = 0;
            }
        }
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (!_isWhole)
        {
            throw new NotSupportedException();
        }

        if (buffer.IsEmpty || _position >= _length)
        {
            return 0;
        }

        var index = (int)(_position / BlockSize);
        if (index != _current)
        {
            _block = _spool is null ? _kept[index] : _spool.Read(index);
            _current = index;
        }

        var start = (int)(_position % BlockSize);
        var count = Math.Min(buffer.Length, _block.Length - start);
        _block.AsSpan(start, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => Task.FromResult(Read(buffer.AsSpan(offset, count)));

    /// <inheritdoc />
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        if (!_isWhole)
        {
            throw new NotSupportedException();
        }

        var place = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => _length + offset,
        };
        _position = place >= 0 ? place : throw new IOException("A place before the beginning.");
        return _position;
    }

    /// <inheritdoc />
    public override void Flush()
    {
        // A block is written when it is full.
    }

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _spool?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Keeps a block: in the memory, or on the disk once there are too many.
    /// </summary>
    /// <param name="block">The block.</param>
    private void Keep(byte[] block)
    {
        if (_spool is null && _kept.Count < KeptBlocks)
        {
            _kept.Add(block);
            return;
        }

        if (_spool is null)
        {
            _spool = open();
            foreach (var kept in _kept)
            {
                _spool.Add(kept);
            }

            _kept.Clear();
        }

        _spool.Add(block);
    }
}

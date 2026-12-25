namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// An object read by ranges: a block at a time, the next one larger while the reading goes on in order, so a part of a file
/// costs about that part and a whole one few requests. Every request names the version the first one saw: an object written
/// again meanwhile is an error, never two versions in one content.
/// </summary>
internal sealed class S3ReadStream : Stream, IReadAhead
{
    /// <summary>
    /// The size of the first block.
    /// </summary>
    public const int FirstBlock = 256 * 1024;

    /// <summary>
    /// The size of the largest block (what one open file keeps in memory).
    /// </summary>
    private const int LargestBlock = 2 * 1024 * 1024;

    /// <summary>
    /// The store.
    /// </summary>
    private readonly S3BlobStore _store;

    /// <summary>
    /// The object's name.
    /// </summary>
    private readonly string _name;

    /// <summary>
    /// The version read (its entity tag).
    /// </summary>
    private readonly string _version;

    /// <summary>
    /// The object's size.
    /// </summary>
    private readonly long _length;

    /// <summary>
    /// The block in memory.
    /// </summary>
    private byte[] _block;

    /// <summary>
    /// Where the block begins.
    /// </summary>
    private long _start;

    /// <summary>
    /// How much of it is filled.
    /// </summary>
    private int _count;

    /// <summary>
    /// The size of the last block asked for.
    /// </summary>
    private int _size = FirstBlock;

    /// <summary>
    /// The position.
    /// </summary>
    private long _position;

    /// <summary>
    /// Initializes a new instance of the <see cref="S3ReadStream"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="name">The object's name.</param>
    /// <param name="block">The first block.</param>
    /// <param name="first">What the first request answered.</param>
    public S3ReadStream(S3BlobStore store, string name, byte[] block, S3Range first)
    {
        _store = store;
        _name = name;
        _block = block;
        _count = first.Count;
        _length = first.Length;
        _version = first.Version;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => true;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _length;

    /// <inheritdoc />
    public override long Position
    {
        get => _position;
        set => Seek(value, SeekOrigin.Begin);
    }

    /// <inheritdoc />
    public async ValueTask LoadAsync(long position, int count, CancellationToken cancellationToken)
    {
        var wanted = (int)Math.Min(count, _length - position);
        if (wanted <= 0 || (position >= _start && position + wanted <= _start + _count))
        {
            return;
        }

        var goesOn = position >= _start && position <= _start + _count;
        _size = Math.Max(wanted, goesOn ? Math.Min(_size * 2, LargestBlock) : FirstBlock);
        if (_block.Length < _size)
        {
            _block = new byte[_size];
        }

        // Nothing is in memory until the whole block is: a failure leaves no half of it behind.
        _count = 0;
        var read = await _store.ReadRangeAsync(_name, position, _block.AsMemory(0, _size), _version, cancellationToken);
        if (read.Length != _length)
        {
            throw new StorageUnavailableException("The stored object changed while it was read.");
        }

        _start = position;
        _count = read.Count;
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!buffer.IsEmpty)
        {
            await LoadAsync(_position, 1, cancellationToken);
        }

        return Take(buffer.Span);
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (!buffer.IsEmpty)
        {
            // Only a reader without LoadAsync before it waits here (a library that reads synchronously).
            LoadAsync(_position, 1, CancellationToken.None).AsTask().GetAwaiter().GetResult();
        }

        return Take(buffer);
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => _length + offset,
        };
        _position = target >= 0 ? target : throw new IOException("A position before the start.");
        return _position;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <summary>
    /// Takes what the block in memory has at the position.
    /// </summary>
    /// <param name="buffer">Where it goes.</param>
    /// <returns>How much there was.</returns>
    private int Take(Span<byte> buffer)
    {
        var offset = _position - _start;
        if (offset < 0 || offset >= _count)
        {
            return 0;
        }

        var count = Math.Min(buffer.Length, _count - (int)offset);
        _block.AsSpan((int)offset, count).CopyTo(buffer);
        _position += count;
        return count;
    }
}

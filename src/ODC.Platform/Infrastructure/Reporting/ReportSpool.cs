using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Files;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// What a large file is made of while it is made, on the disk instead of in the memory: blocks in a temporary file of the
/// private folder, encrypted with a key that is only in the memory of this process. The file goes with the spool; what a
/// killed process left opens to nobody.
/// </summary>
/// <param name="folder">The folder of the temporary file; created with it.</param>
/// <param name="space">Tells whether the disk has room.</param>
internal sealed class ReportSpool(string folder, IStorageSpace space) : IDisposable
{
    /// <summary>
    /// How much is written between two looks at the free space.
    /// </summary>
    private const long Checked = 64L * 1024 * 1024;

    /// <summary>
    /// The size of a nonce.
    /// </summary>
    private const int NonceSize = 12;

    /// <summary>
    /// The size of a tag.
    /// </summary>
    private const int TagSize = 16;

    /// <summary>
    /// Encrypts the blocks: a random key, and the number of a block as its nonce, used once.
    /// </summary>
    private readonly AesGcm _aes = new(RandomNumberGenerator.GetBytes(32), TagSize);

    /// <summary>
    /// Where each block begins and how many bytes of content it has.
    /// </summary>
    private readonly List<(long Offset, int Size)> _blocks = [];

    /// <summary>
    /// The temporary file, once something is written.
    /// </summary>
    private FileStream? _file;

    /// <summary>
    /// Up to which size the disk was found to have room.
    /// </summary>
    private long _room;

    /// <summary>
    /// Gets how many blocks there are.
    /// </summary>
    public int Count => _blocks.Count;

    /// <summary>
    /// Writes a block after the others.
    /// </summary>
    /// <param name="content">The content.</param>
    public void Add(ReadOnlySpan<byte> content)
    {
        _file ??= Open();
        var offset = _blocks.Count == 0 ? 0 : _blocks[^1].Offset + _blocks[^1].Size + TagSize;
        if (offset + content.Length + TagSize > _room)
        {
            if (!space.HasRoomToWork(Checked))
            {
                throw new StorageUnavailableException("The disk has no room for the file that is being made.");
            }

            _room = offset + Checked;
        }

        var block = new byte[content.Length + TagSize];
        Span<byte> nonce = stackalloc byte[NonceSize];
        BinaryPrimitives.WriteInt64BigEndian(nonce[4..], _blocks.Count);
        _aes.Encrypt(nonce, content, block.AsSpan(0, content.Length), block.AsSpan(content.Length));
        _file.Position = offset;
        _file.Write(block);
        _blocks.Add((offset, content.Length));
    }

    /// <summary>
    /// Reads a block.
    /// </summary>
    /// <param name="index">Its number.</param>
    /// <returns>The content.</returns>
    public byte[] Read(int index)
    {
        var (offset, size) = _blocks[index];
        var file = _file ?? throw new InvalidOperationException("Nothing was written.");
        var block = new byte[size + TagSize];
        file.Position = offset;
        file.ReadExactly(block);
        var content = new byte[size];
        Span<byte> nonce = stackalloc byte[NonceSize];
        BinaryPrimitives.WriteInt64BigEndian(nonce[4..], index);
        _aes.Decrypt(nonce, block.AsSpan(0, size), block.AsSpan(size), content);
        return content;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _file?.Dispose();
        _aes.Dispose();
    }

    /// <summary>
    /// Makes the temporary file. On Unix its name goes at once, so nothing is left of it even when the process is killed;
    /// Windows deletes it as it is closed.
    /// </summary>
    /// <returns>The file.</returns>
    private FileStream Open()
    {
        if (!Directory.Exists(folder))
        {
            DurableMoves.CreatePrivateFolder(folder);
        }

        var path = Path.Combine(folder, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + BlobNames.TemporarySuffix);
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        if (!OperatingSystem.IsWindows())
        {
            File.Delete(path);
        }

        return file;
    }
}

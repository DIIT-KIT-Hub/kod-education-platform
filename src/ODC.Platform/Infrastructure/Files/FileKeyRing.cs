using System.Security.Cryptography;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The keys of one owner's files (an organization or the platform): the current one, which every new file is written
/// with, and — while the key is being changed (<see cref="FileKeyRotation"/>, audit finding DB-12) — the previous one, which
/// the files not written again yet still need.
/// </summary>
internal sealed class FileKeyRing
{
    /// <summary>
    /// The size of a key's identifier.
    /// </summary>
    public const int IdSize = 8;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileKeyRing"/> class.
    /// </summary>
    /// <param name="current">The key new files are written with.</param>
    /// <param name="others">The other keys that still open files.</param>
    public FileKeyRing(byte[] current, params IEnumerable<byte[]> others)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(others);
        Keys = [current, .. others];
    }

    /// <summary>
    /// Gets the key new files are written with.
    /// </summary>
    public byte[] Current => Keys[0];

    /// <summary>
    /// Gets every key, the current one first.
    /// </summary>
    public IReadOnlyList<byte[]> Keys { get; }

    /// <summary>
    /// A single key is a ring of its own.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The ring.</returns>
    public static implicit operator FileKeyRing(byte[] key) => new(key);

    /// <summary>
    /// The identifier of a key: the first bytes of an HMAC-SHA256 of a fixed text with it, which tell the keys of an owner
    /// apart and nothing about them.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The identifier (<see cref="IdSize"/> bytes).</returns>
    public static byte[] IdOf(ReadOnlySpan<byte> key) => HMACSHA256.HashData(key, "odc-file-key-id"u8)[..IdSize];

    /// <summary>
    /// Whether one of the keys has an identifier.
    /// </summary>
    /// <param name="id">The identifier a file names (empty: a file of the second version, which names none).</param>
    /// <returns><see langword="true"/> when it does, or when the file names no key.</returns>
    public bool Holds(byte[] id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id.Length == 0 || Keys.Any(key => IdOf(key).AsSpan().SequenceEqual(id));
    }

    /// <summary>
    /// Whether an identifier is the current key's.
    /// </summary>
    /// <param name="id">The identifier a file names.</param>
    /// <returns>The result (<see langword="false"/> for a file that names no key).</returns>
    public bool IsCurrent(byte[] id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return IdOf(Current).AsSpan().SequenceEqual(id);
    }
}

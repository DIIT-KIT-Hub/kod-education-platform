using System.IO.Compression;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Reads the entries of a ZIP container (ASiC) within limits, so a crafted archive cannot exhaust the server's memory:
/// at most <see cref="MaxEntries"/> entries and <see cref="MaxTotalSize"/> bytes unpacked, every entry no larger than
/// it declares.
/// </summary>
internal static class SafeZip
{
    /// <summary>
    /// The most entries a container may have.
    /// </summary>
    public const int MaxEntries = 100;

    /// <summary>
    /// The most bytes all entries may unpack to.
    /// </summary>
    public const long MaxTotalSize = 50L * 1024 * 1024;

    /// <summary>
    /// Reads every entry of a container.
    /// </summary>
    /// <param name="container">The ZIP bytes.</param>
    /// <returns>The entries by full name, or <see langword="null"/> when the container is damaged, too large or holds
    /// two entries of one name.</returns>
    public static Dictionary<string, byte[]>? Read(ReadOnlyMemory<byte> container)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(container.ToArray(), writable: false), ZipArchiveMode.Read);
            if (zip.Entries.Count > MaxEntries)
            {
                return null;
            }

            var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                total += entry.Length;
                if (entry.Length < 0 || total > MaxTotalSize || entries.ContainsKey(entry.FullName))
                {
                    return null;
                }

                if (entry.FullName.EndsWith('/'))
                {
                    // A folder holds nothing itself; one with content would hide it from everyone who lists the files.
                    if (entry.Length > 0)
                    {
                        return null;
                    }

                    continue;
                }

                // The declared size is checked against what the entry really unpacks to.
                var bytes = new byte[entry.Length];
                using var stream = entry.Open();
                stream.ReadExactly(bytes);
                if (stream.ReadByte() >= 0)
                {
                    return null;
                }

                entries[entry.FullName] = bytes;
            }

            return entries;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}

using System.Buffers.Binary;
using System.IO.Compression;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Reads the entries of a ZIP container (ASiC) within limits, so a crafted archive cannot exhaust the server's memory:
/// at most <see cref="MaxEntries"/> entries and <see cref="MaxTotalSize"/> bytes unpacked, every entry no larger than
/// it declares. A container being accepted must also be nothing but those entries (<see cref="HoldsNothingElse"/>,
/// review R3-D03).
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
    /// The signature of the record that ends an archive (the end of the central directory).
    /// </summary>
    private const uint EndSignature = 0x06054b50;

    /// <summary>
    /// The signature of an entry's record in the central directory.
    /// </summary>
    private const uint CentralSignature = 0x02014b50;

    /// <summary>
    /// The signature of the header that stands before an entry's data.
    /// </summary>
    private const uint LocalSignature = 0x04034b50;

    /// <summary>
    /// The signature a data descriptor may begin with.
    /// </summary>
    private const uint DescriptorSignature = 0x08074b50;

    /// <summary>
    /// The length of the record that ends an archive, without a comment.
    /// </summary>
    private const int EndLength = 22;

    /// <summary>
    /// The length of an entry's record in the central directory, before its name.
    /// </summary>
    private const int CentralLength = 46;

    /// <summary>
    /// The length of the header before an entry's data, before its name.
    /// </summary>
    private const int LocalLength = 30;

    /// <summary>
    /// The length of the checksum and the two sizes of an entry, as the directory, the header and a data descriptor
    /// write them one after another.
    /// </summary>
    private const int SizesLength = 12;

    /// <summary>
    /// The length of the identifier and the size before each block of an entry's extra field.
    /// </summary>
    private const int ExtraHeaderLength = 4;

    /// <summary>
    /// The block of an extra field that gives an entry another name (Info-ZIP Unicode Path).
    /// </summary>
    private const int UnicodePath = 0x7075;

    /// <summary>
    /// The block of an extra field that gives an entry a comment (Info-ZIP Unicode Comment).
    /// </summary>
    private const int UnicodeComment = 0x6375;

    /// <summary>
    /// The flag of an entry whose checksum and sizes follow its data (a data descriptor).
    /// </summary>
    private const int DescriptorFlag = 0x0008;

    /// <summary>
    /// Tells whether a ZIP file is nothing but the entries its central directory lists (review R3-D03). A reader takes the
    /// entries from the directory at the end of the file and never looks at the rest, so a container could carry what
    /// nobody signed and no check saw: an entry the directory does not list, another name before an entry's data than in
    /// the directory (programs that read the file from its beginning show that one), a comment of the archive or of an
    /// entry, a folder, bytes between the parts or after the end. Here the file must be, byte for byte, the entries one
    /// after another from its first byte — each a header that repeats the directory's name, method, flags, checksum and
    /// sizes (in a data descriptor where the entry has one), then its data —, then the directory with exactly those
    /// entries, then the end record as the last bytes. An archive in several parts or of the ZIP64 form is none of the
    /// cabinet's. The extra field of an entry gives it no other name and no comment (review R3-E03): unzip and Python show the
    /// name found there instead of the one the cabinet shows. Its other blocks (times, owners) are not read.
    /// </summary>
    /// <param name="container">The ZIP bytes.</param>
    /// <param name="comment">The one comment the archive may have (none by default); it may also have none.</param>
    /// <returns>Whether it is.</returns>
    public static bool HoldsNothingElse(ReadOnlyMemory<byte> container, ReadOnlySpan<byte> comment = default)
    {
        var zip = container.Span;
        var commented = zip.EndsWith(comment) ? comment.Length : 0;
        var end = zip.Length - EndLength - commented;
        if (end < 0 || BinaryPrimitives.ReadUInt32LittleEndian(zip[end..]) != EndSignature)
        {
            return false;
        }

        // One part, every entry counted in it, no comment but the one allowed: the end record is the last bytes of the file.
        var tail = zip[end..];
        int count = BinaryPrimitives.ReadUInt16LittleEndian(tail[10..]);
        long size = BinaryPrimitives.ReadUInt32LittleEndian(tail[12..]);
        long start = BinaryPrimitives.ReadUInt32LittleEndian(tail[16..]);
        if (BinaryPrimitives.ReadUInt16LittleEndian(tail[4..]) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(tail[6..]) != 0
            || BinaryPrimitives.ReadUInt16LittleEndian(tail[8..]) != count || BinaryPrimitives.ReadUInt16LittleEndian(tail[20..]) != commented
            || count > MaxEntries || start + size != end)
        {
            return false;
        }

        // The directory is exactly its records, each of a file (no folder) without a comment.
        var records = new List<(long Local, int Record)>(count);
        var at = (int)start;
        for (var i = 0; i < count; i++)
        {
            if (end - at < CentralLength || BinaryPrimitives.ReadUInt32LittleEndian(zip[at..]) != CentralSignature)
            {
                return false;
            }

            var record = zip.Slice(at, CentralLength);
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(record[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(record[30..]);
            if (BinaryPrimitives.ReadUInt16LittleEndian(record[32..]) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(record[34..]) != 0
                || nameLength == 0 || end - at - CentralLength < nameLength + extraLength
                || zip[at + CentralLength + nameLength - 1] == (byte)'/'
                || Renames(zip.Slice(at + CentralLength + nameLength, extraLength)))
            {
                return false;
            }

            records.Add((BinaryPrimitives.ReadUInt32LittleEndian(record[42..]), at));
            at += CentralLength + nameLength + extraLength;
        }

        if (at != end)
        {
            return false;
        }

        // The entries stand one after another from the first byte to the directory, each as the directory describes it.
        records.Sort(static (a, b) => a.Local.CompareTo(b.Local));
        long next = 0;
        foreach (var (offset, listed) in records)
        {
            if (offset != next || EndOfEntry(zip, listed, start) is not { } after)
            {
                return false;
            }

            next = after;
        }

        return next == start;
    }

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

    /// <summary>
    /// Tells whether the extra field of an entry gives it another name or a comment.
    /// </summary>
    /// <param name="extra">The extra field: blocks of an identifier, a size and the data.</param>
    /// <returns>Whether it does.</returns>
    private static bool Renames(ReadOnlySpan<byte> extra)
    {
        while (extra.Length >= ExtraHeaderLength)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(extra) is UnicodePath or UnicodeComment)
            {
                return true;
            }

            // A block that says it is longer than the field ends the reading, as it does in every program.
            var block = ExtraHeaderLength + BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
            extra = extra[Math.Min(block, extra.Length)..];
        }

        return false;
    }

    /// <summary>
    /// Where an entry ends in the file, when it stands there as its record of the central directory describes it: a
    /// header with the same name, method and flags and no other name in its extra field, then data of the size the directory gives, then — where the flags
    /// say so — a data descriptor; the checksum and the sizes of the directory stand in the descriptor, else in the
    /// header.
    /// </summary>
    /// <param name="zip">The ZIP bytes.</param>
    /// <param name="central">Where the entry's record of the central directory begins.</param>
    /// <param name="directory">Where the central directory begins: the entries end before it.</param>
    /// <returns>The offset of the byte after the entry, or <see langword="null"/> when the entry is not so.</returns>
    private static long? EndOfEntry(ReadOnlySpan<byte> zip, int central, long directory)
    {
        var record = zip.Slice(central, CentralLength);
        long local = BinaryPrimitives.ReadUInt32LittleEndian(record[42..]);
        if (directory - local < LocalLength || BinaryPrimitives.ReadUInt32LittleEndian(zip[(int)local..]) != LocalSignature)
        {
            return null;
        }

        var header = zip.Slice((int)local, LocalLength);
        int flags = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[26..]);
        var data = local + LocalLength + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
        var after = data + BinaryPrimitives.ReadUInt32LittleEndian(record[20..]);
        if (flags != BinaryPrimitives.ReadUInt16LittleEndian(record[8..])
            || BinaryPrimitives.ReadUInt16LittleEndian(header[8..]) != BinaryPrimitives.ReadUInt16LittleEndian(record[10..])
            || nameLength != BinaryPrimitives.ReadUInt16LittleEndian(record[28..])
            || after > directory
            || !zip.Slice((int)local + LocalLength, nameLength).SequenceEqual(zip.Slice(central + CentralLength, nameLength))
            || Renames(zip[((int)local + LocalLength + nameLength)..(int)data]))
        {
            return null;
        }

        var sizes = record.Slice(16, SizesLength);
        if ((flags & DescriptorFlag) == 0)
        {
            return header.Slice(14, SizesLength).SequenceEqual(sizes) ? after : null;
        }

        // A data descriptor is written with its signature or without one: either form must give the directory's values.
        if (directory - after >= SizesLength && zip.Slice((int)after, SizesLength).SequenceEqual(sizes))
        {
            return after + SizesLength;
        }

        if (directory - after >= sizeof(uint) + SizesLength
            && BinaryPrimitives.ReadUInt32LittleEndian(zip[(int)after..]) == DescriptorSignature
            && zip.Slice((int)after + sizeof(uint), SizesLength).SequenceEqual(sizes))
        {
            return after + sizeof(uint) + SizesLength;
        }

        return null;
    }
}

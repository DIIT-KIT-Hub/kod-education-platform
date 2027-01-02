using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An ASiC container written again for a long-term copy (ETSI EN 319 162-1): every entry keeps its packed bytes, its name, its time and
/// its place; only the signature files are replaced. The media type stands first and is not compressed (Annex A.1), and nothing is
/// written beside the entries: no extra field, no comment, no folder, no data descriptor.
/// </summary>
/// <param name="parts">The entries in order, in the form they are written.</param>
internal sealed class AsicContainer(IReadOnlyList<AsicPart> parts)
{
    /// <summary>
    /// The entry of the media type.
    /// </summary>
    private const string MediaType = "mimetype";

    /// <summary>
    /// The signature of the record that ends an archive.
    /// </summary>
    private const uint EndSignature = 0x06054b50;

    /// <summary>
    /// The signature of an entry's record in the central directory.
    /// </summary>
    private const uint CentralSignature = 0x02014b50;

    /// <summary>
    /// The signature of the header before an entry's data.
    /// </summary>
    private const uint LocalSignature = 0x04034b50;

    /// <summary>
    /// The length of the record that ends an archive.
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
    /// The length of what both headers say alike: version, flags, method, time, date, checksum and the two sizes.
    /// </summary>
    private const int SharedLength = 22;

    /// <summary>
    /// The flags kept of an entry: how hard it was compressed and that its name is UTF-8.
    /// </summary>
    private const int KeptFlags = 0x0806;

    /// <summary>
    /// The flag of a name in UTF-8.
    /// </summary>
    private const int Utf8Flag = 0x0800;

    /// <summary>
    /// The flags an entry may have: those kept, and that its checksum follows its data.
    /// </summary>
    private const int KnownFlags = KeptFlags | 0x0008;

    /// <summary>
    /// The method of an entry that is not compressed.
    /// </summary>
    private const int Stored = 0;

    /// <summary>
    /// The method of an entry compressed by Deflate.
    /// </summary>
    private const int Deflated = 8;

    /// <summary>
    /// The version of the format that reads the entries written here.
    /// </summary>
    private const int Version = 20;

    /// <summary>
    /// The polynomial of the checksum (CRC-32 as ZIP writes it).
    /// </summary>
    private const uint Polynomial = 0xEDB88320;

    /// <summary>
    /// Gets the entries in order.
    /// </summary>
    public IReadOnlyList<AsicPart> Parts { get; } = parts;

    /// <summary>
    /// Gets the signed files.
    /// </summary>
    public IReadOnlyList<(string? Name, byte[] Data)> Files { get; } = [.. parts.Where(static p => !AsicEntries.IsMeta(p.Name)).Select(static p => ((string?)p.Name, p.Content))];

    /// <summary>
    /// Gets a value indicating whether an entry holds CAdES signatures.
    /// </summary>
    public bool HoldsCades => Parts.Any(static p => AsicEntries.IsCadesSignature(p.Name));

    /// <summary>
    /// Gets a value indicating whether an entry holds XAdES signatures.
    /// </summary>
    public bool HoldsXades => Parts.Any(static p => AsicEntries.IsXadesSignatures(p.Name));

    /// <summary>
    /// Reads a container of a format, in the form it would be written here.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="format">ASiC-S or ASiC-E.</param>
    /// <returns>The container, or <see langword="null"/> when it holds anything but what the format allows.</returns>
    public static AsicContainer? Read(byte[] content, SignatureFormat format)
    {
        ArgumentNullException.ThrowIfNull(content);
        var comment = Encoding.ASCII.GetBytes($"{MediaType}={AsicEntries.ContainerTypeOf(format)}");
        if (!SafeZip.HoldsNothingElse(content, comment) || SafeZip.Read(content) is not { Count: > 0 } entries || !AsicEntries.AreSound(entries, format)
            || PartsOf(content, entries) is not { } parts)
        {
            return null;
        }

        // The media type first and as it is, whatever the program that made the container did; the others keep their order.
        var type = parts.Find(static p => p.Name == MediaType);
        return new AsicContainer(type is null ? parts : [Plain(type), .. parts.Where(p => p != type)]);
    }

    /// <summary>
    /// The container with some of its entries replaced.
    /// </summary>
    /// <param name="contents">The new content of each replaced entry, by name.</param>
    /// <returns>The container.</returns>
    public AsicContainer With(IReadOnlyDictionary<string, byte[]> contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        return new AsicContainer([.. Parts.Select(p => contents.TryGetValue(p.Name, out var content) ? Packed(p, content) : p)]);
    }

    /// <summary>
    /// Writes the container.
    /// </summary>
    /// <returns>The file.</returns>
    public byte[] Write()
    {
        using var file = new MemoryStream();
        using var directory = new MemoryStream();
        foreach (var part in Parts)
        {
            var local = new byte[LocalLength];
            BinaryPrimitives.WriteUInt32LittleEndian(local, LocalSignature);
            part.Header.CopyTo(local, 4);
            BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(26), (ushort)part.EncodedName.Length);

            var central = new byte[CentralLength];
            BinaryPrimitives.WriteUInt32LittleEndian(central, CentralSignature);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(4), Version);
            part.Header.CopyTo(central, 6);
            BinaryPrimitives.WriteUInt16LittleEndian(central.AsSpan(28), (ushort)part.EncodedName.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(central.AsSpan(42), (uint)file.Length);
            directory.Write(central);
            directory.Write(part.EncodedName);

            file.Write(local);
            file.Write(part.EncodedName);
            file.Write(part.Data);
        }

        var end = new byte[EndLength];
        BinaryPrimitives.WriteUInt32LittleEndian(end, EndSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(end.AsSpan(8), (ushort)Parts.Count);
        BinaryPrimitives.WriteUInt16LittleEndian(end.AsSpan(10), (ushort)Parts.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(12), (uint)directory.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(16), (uint)file.Length);
        file.Write(directory.ToArray());
        file.Write(end);
        return file.ToArray();
    }

    /// <summary>
    /// The entries of a file <see cref="SafeZip"/> has read, with their packed bytes, in the order of the directory.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="entries">Its entries.</param>
    /// <returns>The entries, or <see langword="null"/> for one packed or marked in a way not written here.</returns>
    private static List<AsicPart>? PartsOf(byte[] content, Dictionary<string, byte[]> entries)
    {
        // Past the checks of the container the directory is exactly one record of each entry, and its place is known.
        var end = content.AsSpan().LastIndexOf((ReadOnlySpan<byte>)[0x50, 0x4B, 0x05, 0x06]);
        if (end < 0 || BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(end + 10)) != entries.Count)
        {
            return null;
        }

        var at = (int)BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(end + 16));
        var parts = new List<AsicPart>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var record = content.AsSpan(at, CentralLength);
            int flags = BinaryPrimitives.ReadUInt16LittleEndian(record[8..]);
            int method = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(record[28..]);
            var encoded = content.AsSpan(at + CentralLength, nameLength).ToArray();
            if ((flags & ~KnownFlags) != 0 || method is not (Stored or Deflated) || NameOf(encoded) is not { } name || !entries.TryGetValue(name, out var bytes))
            {
                return null;
            }

            var local = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[42..]);
            var start = local + LocalLength + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(local + 28));
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[20..]);
            var header = record.Slice(6, SharedLength).ToArray();
            BinaryPrimitives.WriteUInt16LittleEndian(header, Version);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), (ushort)((flags & KeptFlags) | FlagOf(encoded)));
            parts.Add(new AsicPart(name, bytes, header, encoded, content.AsSpan(start, size).ToArray()));
            at += CentralLength + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(record[30..]);
        }

        return parts.Select(static p => p.Name).Distinct(StringComparer.Ordinal).Count() == parts.Count ? parts : null;
    }

    /// <summary>
    /// The name of an entry: UTF-8, as the containers' names are read here whether or not they say so.
    /// </summary>
    /// <param name="encoded">Its bytes.</param>
    /// <returns>The name, or <see langword="null"/> for bytes that are no UTF-8.</returns>
    private static string? NameOf(byte[] encoded)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(encoded);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// The flag a name needs to be read alike everywhere.
    /// </summary>
    /// <param name="encoded">The name.</param>
    /// <returns>That of UTF-8 for a name with other letters than ASCII, else none.</returns>
    private static int FlagOf(byte[] encoded) => Ascii.IsValid(encoded) ? 0 : Utf8Flag;

    /// <summary>
    /// An entry as it is, without compression.
    /// </summary>
    /// <param name="part">The entry.</param>
    /// <returns>The entry, not compressed.</returns>
    private static AsicPart Plain(AsicPart part) => Described(part, part.Content, part.Content, Stored);

    /// <summary>
    /// An entry with another content, compressed.
    /// </summary>
    /// <param name="part">The entry.</param>
    /// <param name="content">The new content.</param>
    /// <returns>The entry with that content.</returns>
    private static AsicPart Packed(AsicPart part, byte[] content)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(content);
        }

        return Described(part, content, packed.ToArray(), Deflated);
    }

    /// <summary>
    /// The checksum of a content. Only the media type and the signature files are counted here, so it needs no table.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <returns>The checksum.</returns>
    private static uint ChecksumOf(byte[] content)
    {
        var checksum = uint.MaxValue;
        foreach (var value in content)
        {
            checksum ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                checksum = (checksum & 1) == 0 ? checksum >> 1 : (checksum >> 1) ^ Polynomial;
            }
        }

        return ~checksum;
    }

    /// <summary>
    /// An entry with its content described anew; the name and the time stay.
    /// </summary>
    /// <param name="part">The entry.</param>
    /// <param name="content">The content.</param>
    /// <param name="data">The content as it is packed.</param>
    /// <param name="method">How it is packed.</param>
    /// <returns>The entry as described.</returns>
    private static AsicPart Described(AsicPart part, byte[] content, byte[] data, int method)
    {
        var header = part.Header.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(2)) & Utf8Flag));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)method);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(10), ChecksumOf(content));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(18), (uint)content.Length);
        return part with { Content = content, Header = header, Data = data };
    }
}

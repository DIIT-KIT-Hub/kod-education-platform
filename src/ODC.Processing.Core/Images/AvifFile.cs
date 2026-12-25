using System.Buffers.Binary;

namespace ODC.Processing.Core.Images;

/// <summary>
/// Reads the boxes of an AVIF file (ISO/IEC 14496-12 and 23008-12) without decoding anything: the cabinet checks with it
/// what a processing service answered. Handing those bytes to libvips again would run in the core the very parsers the
/// service isolates, so the picture itself is not verified: a browser decodes it, in its own sandbox. What is verified is
/// that the file is exactly one still picture as our encoder writes it — a brand, one set of properties, items of the AV1
/// kind alone (no EXIF, no XMP, no transformation), every item inside the media data and not a byte outside a box or an
/// item — and the size it declares. Every number is read within its box; a file with anything else is no AVIF here.
/// </summary>
public static class AvifFile
{
    /// <summary>
    /// The length of a box's own header: its size and its kind.
    /// </summary>
    private const int HeaderLength = 8;

    /// <summary>
    /// The length of a version and flags.
    /// </summary>
    private const int VersionLength = 4;

    /// <summary>
    /// The most items: the picture and its transparency, with room to spare.
    /// </summary>
    private const int MaxItems = 8;

    /// <summary>
    /// Reads the size of the picture.
    /// </summary>
    /// <param name="file">The whole file.</param>
    /// <param name="width">The width it declares.</param>
    /// <param name="height">The height it declares.</param>
    /// <returns>Whether the file is one still AVIF picture and nothing else.</returns>
    public static bool TryReadSize(ReadOnlySpan<byte> file, out int width, out int height)
    {
        (width, height) = (0, 0);
        if (!TryNext(ref file, out var kind, out var brands, out var position) || !kind.SequenceEqual("ftyp"u8) || !IsStillAvif(brands)
            || !TryNext(ref file, out kind, out var meta, out var length) || !kind.SequenceEqual("meta"u8))
        {
            return false;
        }

        position += length + HeaderLength;
        return TryNext(ref file, out kind, out var data, out _) && kind.SequenceEqual("mdat"u8) && file.IsEmpty
            && IsPicture(meta, position, data.Length, out width, out height);
    }

    /// <summary>
    /// Takes the next box off the front of what is left.
    /// </summary>
    /// <param name="rest">What is left; the box is cut off it.</param>
    /// <param name="kind">The four letters of the kind.</param>
    /// <param name="content">What the box holds.</param>
    /// <param name="length">The length of the whole box.</param>
    /// <returns>Whether there was a box that lies inside what is left.</returns>
    private static bool TryNext(ref ReadOnlySpan<byte> rest, out ReadOnlySpan<byte> kind, out ReadOnlySpan<byte> content, out int length)
    {
        kind = default;
        content = default;
        length = 0;
        if (rest.Length < HeaderLength)
        {
            return false;
        }

        // The sizes 0 (to the end of the file) and 1 (64 bits) are never needed for a rendition.
        var size = BinaryPrimitives.ReadUInt32BigEndian(rest);
        if (size < HeaderLength || size > (uint)rest.Length)
        {
            return false;
        }

        length = (int)size;
        kind = rest.Slice(4, 4);
        content = rest[HeaderLength..length];
        rest = rest[length..];
        return true;
    }

    /// <summary>
    /// Whether the brands name a still AVIF picture.
    /// </summary>
    /// <param name="brands">The content of the box <c>ftyp</c>.</param>
    /// <returns>Whether they do.</returns>
    private static bool IsStillAvif(ReadOnlySpan<byte> brands) => brands.Length >= 8 && brands.Length % 4 == 0 && brands.StartsWith("avif"u8);

    /// <summary>
    /// Reads the description of the picture.
    /// </summary>
    /// <param name="meta">The content of the box <c>meta</c>.</param>
    /// <param name="dataStart">Where the media data begins in the file.</param>
    /// <param name="dataLength">How long it is.</param>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <returns>Whether it describes one picture within the media data.</returns>
    private static bool IsPicture(ReadOnlySpan<byte> meta, int dataStart, int dataLength, out int width, out int height)
    {
        (width, height) = (0, 0);
        if (meta.Length < VersionLength || BinaryPrimitives.ReadUInt32BigEndian(meta) != 0)
        {
            return false;
        }

        meta = meta[VersionLength..];
        var (handlers, primaries, locations, lists, properties) = (0, 0, 0, 0, 0);
        while (!meta.IsEmpty)
        {
            if (!TryNext(ref meta, out var kind, out var content, out _))
            {
                return false;
            }

            bool isRight;
            if (kind.SequenceEqual("hdlr"u8))
            {
                handlers++;
                isRight = content.Length >= 12 && content.Slice(8, 4).SequenceEqual("pict"u8);
            }
            else if (kind.SequenceEqual("pitm"u8))
            {
                primaries++;
                isRight = content.Length is 6 or 8;
            }
            else if (kind.SequenceEqual("iloc"u8))
            {
                locations++;
                isRight = CoversData(content, dataStart, dataLength);
            }
            else if (kind.SequenceEqual("iinf"u8))
            {
                lists++;
                isRight = HoldsOnlyPictures(content);
            }
            else if (kind.SequenceEqual("iprp"u8))
            {
                properties++;
                isRight = TryReadProperties(content, out width, out height);
            }
            else
            {
                // References between the items: the transparency belongs to the picture.
                isRight = kind.SequenceEqual("iref"u8);
            }

            if (!isRight)
            {
                return false;
            }
        }

        return (handlers, primaries, locations, lists, properties) == (1, 1, 1, 1, 1);
    }

    /// <summary>
    /// Whether the items lie one after another over the whole media data: nothing outside it is pointed at and nothing in
    /// it is left unnamed.
    /// </summary>
    /// <param name="content">The content of the box <c>iloc</c>.</param>
    /// <param name="dataStart">Where the media data begins in the file.</param>
    /// <param name="dataLength">How long it is.</param>
    /// <returns>Whether they do.</returns>
    private static bool CoversData(ReadOnlySpan<byte> content, int dataStart, int dataLength)
    {
        var reader = new FieldReader(content);
        var version = reader.Read(1);
        _ = reader.Read(3);
        var sizes = reader.Read(2);
        var (offsetSize, lengthSize, baseSize, indexSize) = ((int)(sizes >> 12), (int)((sizes >> 8) & 15), (int)((sizes >> 4) & 15), (int)(sizes & 15));
        var items = reader.Read(version < 2 ? 2 : 4);
        if (version > 2 || items is 0 or > MaxItems)
        {
            return false;
        }

        ulong next = (uint)dataStart;
        for (var item = 0UL; item < items; item++)
        {
            _ = reader.Read(version < 2 ? 2 : 4);

            // Where the offsets count from: the file (0) is the only way our encoder writes.
            var method = version == 0 ? 0 : reader.Read(2);
            var source = reader.Read(2);
            var start = reader.Read(baseSize);
            var extents = reader.Read(2);
            if (method != 0 || source != 0 || extents != 1)
            {
                return false;
            }

            _ = version == 0 ? 0 : reader.Read(indexSize);
            var offset = reader.Read(offsetSize);
            var length = reader.Read(lengthSize);
            if (reader.HasFailed || length is 0 or > int.MaxValue || start > int.MaxValue || offset > int.MaxValue || start + offset != next)
            {
                return false;
            }

            next += length;
        }

        return reader.IsAtEnd && next == (ulong)dataStart + (ulong)dataLength;
    }

    /// <summary>
    /// Whether every item is an AV1 picture: a file with EXIF, XMP or anything else carries what a rendition never has.
    /// </summary>
    /// <param name="content">The content of the box <c>iinf</c>.</param>
    /// <returns>Whether they are.</returns>
    private static bool HoldsOnlyPictures(ReadOnlySpan<byte> content)
    {
        var reader = new FieldReader(content);
        var version = reader.Read(1);
        _ = reader.Read(3);
        var items = reader.Read(version == 0 ? 2 : 4);
        if (reader.HasFailed || version > 1 || items is 0 or > MaxItems)
        {
            return false;
        }

        var rest = reader.Rest;
        for (var item = 0UL; item < items; item++)
        {
            if (!TryNext(ref rest, out var kind, out var entry, out _) || !kind.SequenceEqual("infe"u8))
            {
                return false;
            }

            var field = new FieldReader(entry);
            var entryVersion = field.Read(1);
            _ = field.Read(3);
            _ = field.Read(entryVersion == 3 ? 4 : 2);
            _ = field.Read(2);
            if (field.HasFailed || entryVersion is not (2 or 3) || !field.Rest.StartsWith("av01"u8))
            {
                return false;
            }
        }

        return rest.IsEmpty;
    }

    /// <summary>
    /// Reads the properties: every size the same, and none that turns, mirrors or cuts the picture.
    /// </summary>
    /// <param name="content">The content of the box <c>iprp</c>.</param>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <returns>Whether they are those of one picture.</returns>
    private static bool TryReadProperties(ReadOnlySpan<byte> content, out int width, out int height)
    {
        (width, height) = (0, 0);
        if (!TryNext(ref content, out var kind, out var properties, out _) || !kind.SequenceEqual("ipco"u8)
            || !TryNext(ref content, out kind, out _, out _) || !kind.SequenceEqual("ipma"u8) || !content.IsEmpty)
        {
            return false;
        }

        while (!properties.IsEmpty)
        {
            if (!TryNext(ref properties, out kind, out var property, out _))
            {
                return false;
            }

            if (!kind.SequenceEqual("ispe"u8))
            {
                if (!IsHarmless(kind))
                {
                    return false;
                }

                continue;
            }

            var reader = new FieldReader(property);
            var version = reader.Read(4);
            var (across, down) = (reader.Read(4), reader.Read(4));
            var isFirst = width == 0;
            if (!reader.IsAtEnd || version != 0 || across is 0 or > int.MaxValue || down is 0 or > int.MaxValue
                || (!isFirst && ((int)across != width || (int)down != height)))
            {
                return false;
            }

            (width, height) = ((int)across, (int)down);
        }

        return width > 0;
    }

    /// <summary>
    /// Whether a property only describes the samples: the decoder's settings, the bits, the colours, the shape of a pixel
    /// and the kind of an auxiliary picture.
    /// </summary>
    /// <param name="kind">The kind of the property.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsHarmless(ReadOnlySpan<byte> kind)
        => kind.SequenceEqual("av1C"u8) || kind.SequenceEqual("pixi"u8) || kind.SequenceEqual("colr"u8) || kind.SequenceEqual("pasp"u8) || kind.SequenceEqual("auxC"u8);

    /// <summary>
    /// Reads numbers one after another; a number beyond the end is 0 and remembered as a failure.
    /// </summary>
    /// <param name="content">What is read.</param>
    private ref struct FieldReader(ReadOnlySpan<byte> content)
    {
        /// <summary>
        /// Gets what is not read yet.
        /// </summary>
        public ReadOnlySpan<byte> Rest { get; private set; } = content;

        /// <summary>
        /// Gets a value indicating whether a number lay beyond the end or had an unknown length.
        /// </summary>
        public bool HasFailed { get; private set; }

        /// <summary>
        /// Gets a value indicating whether everything was read, and nothing beyond it.
        /// </summary>
        public readonly bool IsAtEnd => !HasFailed && Rest.IsEmpty;

        /// <summary>
        /// Reads a big-endian number.
        /// </summary>
        /// <param name="length">How many bytes it takes (0: it is not there and counts as 0).</param>
        /// <returns>The number.</returns>
        public ulong Read(int length)
        {
            if (length > 8 || length > Rest.Length)
            {
                HasFailed = true;
                return 0;
            }

            var value = 0UL;
            foreach (var part in Rest[..length])
            {
                value = (value << 8) | part;
            }

            Rest = Rest[length..];
            return value;
        }
    }
}

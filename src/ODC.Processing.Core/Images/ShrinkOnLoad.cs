using System.Buffers.Binary;

namespace ODC.Processing.Core.Images;

/// <summary>
/// Tells by the structure of a JPEG or a WebP file whether its decoder may shrink the photo as it reads it. A JPEG in several
/// scans (a progressive one) and a lossless or animated WebP are kept whole in memory first, whatever size is asked for:
/// 300 to 460 MB for 64 million pixels (review R8-E03). What cannot be read here counts as kept whole.
/// </summary>
internal static class ShrinkOnLoad
{
    /// <summary>
    /// The length of the header of a WebP file: <c>RIFF</c>, the size and <c>WEBP</c>.
    /// </summary>
    private const int WebpHeaderLength = 12;

    /// <summary>
    /// The length of a chunk's own header: its kind and its size.
    /// </summary>
    private const int ChunkHeaderLength = 8;

    /// <summary>
    /// Whether the decoder of a JPEG file reads it row by row: the first scan of a sequential frame holds every component.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>Whether it does.</returns>
    public static bool AppliesToJpeg(ReadOnlySpan<byte> file)
    {
        var components = 0;
        var position = 2;
        while (TryFindMarker(file, ref position, out var marker))
        {
            // The markers without a length: a temporary one and the restarts.
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                continue;
            }

            if (position + 2 > file.Length)
            {
                return false;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(file[position..]);
            if (length < 2 || position + length > file.Length)
            {
                return false;
            }

            var content = file.Slice(position + 2, length - 2);
            switch (marker)
            {
                // The scan: how many components it holds.
                case 0xDA:
                    return components > 0 && content.Length > 0 && content[0] == components;

                // The sequential frames of the Huffman coding: their components follow the precision and both sides.
                case 0xC0 or 0xC1 when content.Length > 5 && components == 0:
                    components = content[5];
                    break;

                // The tables (Huffman, arithmetic) stand among the numbers of the frames; every other frame is progressive, lossless
                // or arithmetic.
                case >= 0xC0 and <= 0xCF and not (0xC4 or 0xCC):
                    return false;
            }

            position += length;
        }

        return false;
    }

    /// <summary>
    /// Whether the decoder of a WebP file reads it row by row: one lossy picture.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>Whether it does.</returns>
    public static bool AppliesToWebp(ReadOnlySpan<byte> file)
    {
        var rest = file.Length > WebpHeaderLength ? file[WebpHeaderLength..] : default;
        while (rest.Length >= ChunkHeaderLength)
        {
            var kind = rest[..4];
            if (kind.SequenceEqual("VP8 "u8))
            {
                return true;
            }

            // The lossless picture and the frames of an animation; anything else stands before the picture.
            if (kind.SequenceEqual("VP8L"u8) || kind.SequenceEqual("ANMF"u8))
            {
                return false;
            }

            // A chunk of an odd length is followed by a byte of padding.
            var length = ChunkHeaderLength + (long)BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]);
            length += length % 2;
            if (length > rest.Length)
            {
                return false;
            }

            rest = rest[(int)length..];
        }

        return false;
    }

    /// <summary>
    /// Finds the next marker of a JPEG file the way its decoder does: bytes before one and a stuffed zero are passed over.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="position">Where to look; after the marker once it is found.</param>
    /// <param name="marker">The second byte of the marker.</param>
    /// <returns>Whether there is one.</returns>
    private static bool TryFindMarker(ReadOnlySpan<byte> file, ref int position, out byte marker)
    {
        marker = 0;
        while (marker == 0)
        {
            var next = position < file.Length ? file[position..].IndexOf((byte)0xFF) : -1;
            if (next < 0)
            {
                return false;
            }

            // Any number of the fill bytes 0xFF may stand before the second byte.
            position += next;
            var filled = file[position..].IndexOfAnyExcept((byte)0xFF);
            if (filled < 0)
            {
                return false;
            }

            position += filled;
            marker = file[position++];
        }

        return true;
    }
}

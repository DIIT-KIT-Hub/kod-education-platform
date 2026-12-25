using System.Buffers.Binary;
using ODC.Processing.Core.Images;

namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The answer with the renditions of an image, as bytes: the four letters <c>ODCR</c>, then five big-endian 32-bit numbers
/// — the version of the format (1), the width and the height of the main rendition, its length and that of the thumbnail —,
/// then the two files, and nothing after them.
/// </summary>
public static class RenditionFrame
{
    /// <summary>
    /// The media type of the answer.
    /// </summary>
    public const string ContentType = "application/vnd.odc.renditions";

    /// <summary>
    /// The length of what stands before the files.
    /// </summary>
    public const int HeaderLength = 24;

    /// <summary>
    /// The version of the format.
    /// </summary>
    private const uint Version = 1;

    /// <summary>
    /// Writes the renditions.
    /// </summary>
    /// <param name="image">The renditions.</param>
    /// <returns>The answer.</returns>
    public static byte[] Write(EncodedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var frame = new byte[HeaderLength + image.Main.Length + image.Thumbnail.Length];
        var span = frame.AsSpan();
        "ODCR"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], Version);
        BinaryPrimitives.WriteInt32BigEndian(span[8..], image.Width);
        BinaryPrimitives.WriteInt32BigEndian(span[12..], image.Height);
        BinaryPrimitives.WriteInt32BigEndian(span[16..], image.Main.Length);
        BinaryPrimitives.WriteInt32BigEndian(span[20..], image.Thumbnail.Length);
        image.Main.CopyTo(span[HeaderLength..]);
        image.Thumbnail.CopyTo(span[(HeaderLength + image.Main.Length)..]);
        return frame;
    }

    /// <summary>
    /// Reads the renditions; whether they may be kept is another question (<see cref="RenditionCheck"/>).
    /// </summary>
    /// <param name="frame">The answer, already within its limit.</param>
    /// <returns>The renditions, or <see langword="null"/> when the answer is not exactly in this format.</returns>
    public static EncodedImage? Read(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < HeaderLength || !frame.StartsWith("ODCR"u8) || BinaryPrimitives.ReadUInt32BigEndian(frame[4..]) != Version)
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(frame[8..]);
        var height = BinaryPrimitives.ReadInt32BigEndian(frame[12..]);
        var main = BinaryPrimitives.ReadInt32BigEndian(frame[16..]);
        var thumbnail = BinaryPrimitives.ReadInt32BigEndian(frame[20..]);
        if (width <= 0 || height <= 0 || main <= 0 || thumbnail <= 0 || (long)HeaderLength + main + thumbnail != frame.Length)
        {
            return null;
        }

        return new EncodedImage(frame.Slice(HeaderLength, main).ToArray(), frame[(HeaderLength + main)..].ToArray(), width, height);
    }
}

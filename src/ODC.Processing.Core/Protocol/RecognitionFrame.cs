using System.Buffers.Binary;
using System.Text;

namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The answer with the words of a scan, as bytes: the four letters <c>ODCT</c>, then three big-endian 32-bit numbers — the
/// version of the format (1), the number of pages read (at least 1) and whether the scan holds more (0 or 1) —, then the text
/// in UTF-8 to the end. A scan without words is an answer too, so the text may be empty.
/// </summary>
public static class RecognitionFrame
{
    /// <summary>
    /// The media type of the answer.
    /// </summary>
    public const string ContentType = "application/vnd.odc.text";

    /// <summary>
    /// The length of what stands before the text.
    /// </summary>
    public const int HeaderLength = 20;

    /// <summary>
    /// The largest answer.
    /// </summary>
    public const int MaxLength = HeaderLength + ProcessingLimits.MaxRecognizedBytes;

    /// <summary>
    /// The version of the format.
    /// </summary>
    private const uint Version = 2;

    /// <summary>
    /// UTF-8 that refuses anything else.
    /// </summary>
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Writes a text.
    /// </summary>
    /// <param name="recognized">The text, within <see cref="ProcessingLimits.MaxRecognizedBytes"/>.</param>
    /// <returns>The answer.</returns>
    public static byte[] Write(RecognizedText recognized)
    {
        ArgumentNullException.ThrowIfNull(recognized);
        var frame = new byte[HeaderLength + Strict.GetByteCount(recognized.Text)];
        var span = frame.AsSpan();
        "ODCT"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], Version);
        BinaryPrimitives.WriteInt32BigEndian(span[8..], recognized.Pages);
        BinaryPrimitives.WriteInt32BigEndian(span[12..], recognized.IsTruncated ? 1 : 0);
        BinaryPrimitives.WriteInt32BigEndian(span[16..], recognized.NextPage);
        _ = Strict.GetBytes(recognized.Text, span[HeaderLength..]);
        return frame;
    }

    /// <summary>
    /// Reads a text.
    /// </summary>
    /// <param name="frame">The answer.</param>
    /// <returns>The text, or <see langword="null"/> when the answer is not exactly in this format.</returns>
    public static RecognizedText? Read(ReadOnlySpan<byte> frame)
    {
        if (frame.Length is < HeaderLength or > MaxLength || !frame.StartsWith("ODCT"u8) || BinaryPrimitives.ReadUInt32BigEndian(frame[4..]) != Version)
        {
            return null;
        }

        var pages = BinaryPrimitives.ReadInt32BigEndian(frame[8..]);
        var truncated = BinaryPrimitives.ReadInt32BigEndian(frame[12..]);
        var next = BinaryPrimitives.ReadInt32BigEndian(frame[16..]);

        // An answer without a page is one only when it says where to go on: the pages it covered could not be read.
        if (pages < 0 || next < 0 || (pages == 0 && next == 0) || truncated is not (0 or 1))
        {
            return null;
        }

        try
        {
            return new RecognizedText(Strict.GetString(frame[HeaderLength..]), pages, truncated == 1, next);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}

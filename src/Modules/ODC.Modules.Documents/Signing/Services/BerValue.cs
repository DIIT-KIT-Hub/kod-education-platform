using System.Formats.Asn1;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One encoded value of a file as it stands there: nothing of it is decoded and written again, so what is put together from
/// such values keeps every byte of them.
/// </summary>
/// <param name="Tag">The tag.</param>
/// <param name="Encoded">The whole value: tag, length, content and, of an indefinite length, its end.</param>
/// <param name="Content">The content alone.</param>
/// <param name="IsIndefinite">Whether its length is indefinite (BER).</param>
internal sealed record BerValue(Asn1Tag Tag, ReadOnlyMemory<byte> Encoded, ReadOnlyMemory<byte> Content, bool IsIndefinite)
{
    /// <summary>
    /// The identifier octet of a sequence.
    /// </summary>
    public const byte SequenceTag = 0x30;

    /// <summary>
    /// The identifier octet of a set.
    /// </summary>
    public const byte SetTag = 0x31;

    /// <summary>
    /// The identifier octet of a constructed value of the context tag 0.
    /// </summary>
    public const byte FirstContextTag = 0xA0;

    /// <summary>
    /// The identifier octet of a constructed value of the context tag 1.
    /// </summary>
    public const byte SecondContextTag = 0xA1;

    /// <summary>
    /// Reads the first of the values laid one after another.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The first one.</returns>
    /// <exception cref="AsnContentException">There is none.</exception>
    public static BerValue Read(ReadOnlyMemory<byte> values)
        => AsnDecoder.TryReadEncodedValue(values.Span, AsnEncodingRules.BER, out var tag, out var offset, out var length, out var consumed)
            ? new BerValue(tag, values[..consumed], values.Slice(offset, length), consumed != offset + length)
            : throw new AsnContentException("The value cannot be read.");

    /// <summary>
    /// Reads values laid one after another.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <param name="most">The most there may be.</param>
    /// <returns>The values in their order.</returns>
    /// <exception cref="AsnContentException">One cannot be read, or there are more.</exception>
    public static IReadOnlyList<BerValue> ReadAll(ReadOnlyMemory<byte> values, int most)
    {
        var read = new List<BerValue>();
        while (!values.IsEmpty)
        {
            if (read.Count == most)
            {
                throw new AsnContentException("There are too many values.");
            }

            var value = Read(values);
            read.Add(value);
            values = values[value.Encoded.Length..];
        }

        return read;
    }

    /// <summary>
    /// Writes a constructed value around parts that are taken as they are.
    /// </summary>
    /// <param name="tag">The identifier octet.</param>
    /// <param name="isIndefinite">Whether to write an indefinite length.</param>
    /// <param name="parts">The parts of the content.</param>
    /// <returns>The value.</returns>
    public static byte[] Write(byte tag, bool isIndefinite, IReadOnlyList<ReadOnlyMemory<byte>> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var length = 0;
        foreach (var part in parts)
        {
            length = checked(length + part.Length);
        }

        byte[] lengthOctets = isIndefinite ? [0x80] : LengthOf(length);
        byte[] header = [tag, .. lengthOctets];
        var written = new byte[checked(header.Length + length + (isIndefinite ? 2 : 0))];
        header.CopyTo(written, 0);
        var at = header.Length;
        foreach (var part in parts)
        {
            part.CopyTo(written.AsMemory(at));
            at += part.Length;
        }

        return written;
    }

    /// <summary>
    /// Writes the same wrapper around another content: the tag and the kind of its length stay.
    /// </summary>
    /// <param name="parts">The parts of the content.</param>
    /// <returns>The value.</returns>
    public byte[] Around(IReadOnlyList<ReadOnlyMemory<byte>> parts) => Write(Encoded.Span[0], IsIndefinite, parts);

    /// <summary>
    /// The octets of a definite length, the shortest ones.
    /// </summary>
    /// <param name="length">The length.</param>
    /// <returns>The octets.</returns>
    private static byte[] LengthOf(int length)
    {
        if (length < 0x80)
        {
            return [(byte)length];
        }

        var octets = new List<byte>();
        for (var left = length; left > 0; left >>= 8)
        {
            octets.Insert(0, (byte)(left & 0xFF));
        }

        octets.Insert(0, (byte)(0x80 | octets.Count));
        return [.. octets];
    }
}

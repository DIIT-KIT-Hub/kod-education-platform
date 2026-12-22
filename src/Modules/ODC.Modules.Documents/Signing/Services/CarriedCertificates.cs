using System.Formats.Asn1;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Finds every certificate a signature carries, wherever it stands: the certificates of the CMS, the full certificate
/// values and the time-stamp tokens of its unsigned attributes, the certificates inside OCSP answers, whatever holds them
/// (audit SIG-04). A verifier that builds chains may take a certification authority from any of these places, so what
/// is checked is not a list of known places but every value of the encoding that has the shape of a certificate. The
/// signed content itself is left out: a document may well be a bundle of certificates.
/// <para>
/// The encoding is walked without exceptions within <see cref="MaxDepth"/> and <see cref="MaxValues"/>; what goes beyond
/// them, or cannot be read to its end, is no readable signature.
/// </para>
/// </summary>
internal static class CarriedCertificates
{
    /// <summary>
    /// How deep the values may lie in one another.
    /// </summary>
    public const int MaxDepth = 64;

    /// <summary>
    /// How many values one signature may hold.
    /// </summary>
    public const int MaxValues = 1_000_000;

    /// <summary>
    /// The identifier of CMS SignedData.
    /// </summary>
    private const string SignedDataOid = "1.2.840.113549.1.7.2";

    /// <summary>
    /// The shape of what a certificate signs after its version: the serial number, the algorithm, the issuer, the
    /// validity, the subject and the public key.
    /// </summary>
    private static readonly UniversalTagNumber[] Shape =
    [
        UniversalTagNumber.Integer,
        UniversalTagNumber.Sequence,
        UniversalTagNumber.Sequence,
        UniversalTagNumber.Sequence,
        UniversalTagNumber.Sequence,
        UniversalTagNumber.Sequence,
    ];

    /// <summary>
    /// Finds the certificates a CMS SignedData carries outside its encapsulated content.
    /// </summary>
    /// <param name="cms">The CMS file (BER or DER).</param>
    /// <returns>The encodings of the certificates, or <see langword="null"/> when the file cannot be walked.</returns>
    public static IReadOnlyList<byte[]>? OfCms(ReadOnlyMemory<byte> cms)
    {
        var found = new List<byte[]>();
        var left = MaxValues;
        try
        {
            var outer = new AsnReader(cms, AsnEncodingRules.BER).ReadSequence();
            if (outer.ReadObjectIdentifier() != SignedDataOid)
            {
                return null;
            }

            var signedData = outer.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
            signedData.ReadEncodedValue();
            signedData.ReadEncodedValue();
            signedData.ReadEncodedValue();
            while (signedData.HasData)
            {
                if (!Walk(signedData.ReadEncodedValue(), 0, required: true, ref left, found))
                {
                    return null;
                }
            }

            return found;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds the certificates any other encoded value carries (a time-stamp token, an OCSP answer).
    /// </summary>
    /// <param name="value">The value (BER or DER).</param>
    /// <returns>The encodings of the certificates, or <see langword="null"/> when the value cannot be walked.</returns>
    public static IReadOnlyList<byte[]>? OfValue(ReadOnlyMemory<byte> value)
    {
        var found = new List<byte[]>();
        var left = MaxValues;
        return Walk(value, 0, required: true, ref left, found) ? found : null;
    }

    /// <summary>
    /// Walks values laid one after another.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <param name="depth">How deep they lie.</param>
    /// <param name="required">Whether they must be values (the content of an octet string need not be).</param>
    /// <param name="left">How many values may still be read.</param>
    /// <param name="found">The certificates found.</param>
    /// <returns>Whether they could be walked.</returns>
    private static bool Walk(ReadOnlyMemory<byte> values, int depth, bool required, ref int left, List<byte[]> found)
    {
        if (depth > MaxDepth)
        {
            return false;
        }

        while (!values.IsEmpty)
        {
            if (--left < 0)
            {
                return false;
            }

            if (!AsnDecoder.TryReadEncodedValue(values.Span, AsnEncodingRules.BER, out var tag, out var offset, out var length, out var consumed))
            {
                return !required;
            }

            var content = values.Slice(offset, length);
            if (IsCertificate(tag, content))
            {
                found.Add(values[..consumed].ToArray());
            }

            if (tag.IsConstructed)
            {
                if (!Walk(content, depth + 1, required, ref left, found))
                {
                    return false;
                }

                // An octet string in pieces: what they hold together is walked too.
                if (IsOctets(tag) && !Walk(Joined(content), depth + 1, required: false, ref left, found))
                {
                    return false;
                }
            }
            else if (IsOctets(tag) && length > 1 && content.Span[0] == 0x30 && !Walk(content, depth + 1, required: false, ref left, found))
            {
                return false;
            }

            values = values[consumed..];
        }

        return true;
    }

    /// <summary>
    /// Whether a value has the shape of a certificate: a sequence of what is signed, the algorithm and the signature,
    /// where what is signed has the shape of <see cref="Shape"/> after an optional version.
    /// </summary>
    /// <param name="tag">The value's tag.</param>
    /// <param name="content">Its content.</param>
    /// <returns>Whether it has.</returns>
    private static bool IsCertificate(Asn1Tag tag, ReadOnlyMemory<byte> content)
    {
        if (tag != Asn1Tag.Sequence
            || !Next(ref content, out var first, out var signed) || first != Asn1Tag.Sequence
            || !Next(ref content, out var second, out _) || second != Asn1Tag.Sequence
            || !Next(ref content, out var third, out _) || third.TagClass != TagClass.Universal || third.TagValue != (int)UniversalTagNumber.BitString)
        {
            return false;
        }

        var version = signed;
        if (Next(ref version, out var opening, out _) && opening.TagClass == TagClass.ContextSpecific && opening.TagValue == 0)
        {
            signed = version;
        }

        foreach (var expected in Shape)
        {
            if (!Next(ref signed, out var part, out _) || part.TagClass != TagClass.Universal || part.TagValue != (int)expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Reads the next value.
    /// </summary>
    /// <param name="values">The values; the rest afterwards.</param>
    /// <param name="tag">The value's tag.</param>
    /// <param name="content">Its content.</param>
    /// <returns>Whether there was one.</returns>
    private static bool Next(ref ReadOnlyMemory<byte> values, out Asn1Tag tag, out ReadOnlyMemory<byte> content)
    {
        content = default;
        if (!AsnDecoder.TryReadEncodedValue(values.Span, AsnEncodingRules.BER, out tag, out var offset, out var length, out var consumed))
        {
            return false;
        }

        content = values.Slice(offset, length);
        values = values[consumed..];
        return true;
    }

    /// <summary>
    /// Whether a tag is an octet string's.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsOctets(Asn1Tag tag) => tag.TagClass == TagClass.Universal && tag.TagValue == (int)UniversalTagNumber.OctetString;

    /// <summary>
    /// Joins the pieces of an octet string (pieces of pieces are left to the walk of the pieces themselves).
    /// </summary>
    /// <param name="pieces">The pieces.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Joined(ReadOnlyMemory<byte> pieces)
    {
        using var joined = new MemoryStream();
        while (Next(ref pieces, out _, out var piece))
        {
            joined.Write(piece.Span);
        }

        return joined.ToArray();
    }
}

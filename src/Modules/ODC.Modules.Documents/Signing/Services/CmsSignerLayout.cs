using System.Formats.Asn1;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One signer of a CMS signed-data file as the file encodes it (RFC 5652 §5.3).
/// </summary>
/// <param name="Encoded">The whole signer.</param>
/// <param name="Signed">The fields an archive time-stamp covers, in the order of the file: the version, the signer's
/// identifier, the digest algorithm, the signed attributes, the signature algorithm and the signature.</param>
/// <param name="SignedAttributes">The signed attributes.</param>
/// <param name="Unsigned">The set of the unsigned attributes, or <see langword="null"/> when there is none.</param>
/// <param name="Attributes">The unsigned attributes.</param>
internal sealed record CmsSignerLayout(
    BerValue Encoded,
    IReadOnlyList<BerValue> Signed,
    IReadOnlyList<CmsAttribute> SignedAttributes,
    BerValue? Unsigned,
    IReadOnlyList<CmsAttribute> Attributes)
{
    /// <summary>
    /// The number of fields before the unsigned attributes.
    /// </summary>
    private const int SignedFields = 6;

    /// <summary>
    /// Gets the identifier of the digest algorithm.
    /// </summary>
    public string DigestAlgorithm => new AsnReader(Signed[2].Content, AsnEncodingRules.BER).ReadObjectIdentifier();

    /// <summary>
    /// Reads a signer.
    /// </summary>
    /// <param name="encoded">The signer.</param>
    /// <param name="most">The most values of one set.</param>
    /// <returns>Its fields as they are written.</returns>
    /// <exception cref="AsnContentException">It is no signer with signed attributes.</exception>
    public static CmsSignerLayout Read(BerValue encoded, int most)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        var fields = BerValue.ReadAll(encoded.Content, SignedFields + 1);
        if (encoded.Tag != Asn1Tag.Sequence
            || fields.Count < SignedFields
            || fields[0].Tag != Asn1Tag.Integer
            || (fields[1].Tag != Asn1Tag.Sequence && !IsContext(fields[1].Tag, 0))
            || fields[2].Tag != Asn1Tag.Sequence
            || !IsContext(fields[3].Tag, 0) || !fields[3].Tag.IsConstructed
            || fields[4].Tag != Asn1Tag.Sequence
            || !fields[5].Tag.HasSameClassAndValue(Asn1Tag.PrimitiveOctetString))
        {
            throw new AsnContentException("No signer with signed attributes.");
        }

        var unsigned = fields.Count > SignedFields ? fields[SignedFields] : null;
        if (unsigned is not null && (!IsContext(unsigned.Tag, 1) || !unsigned.Tag.IsConstructed))
        {
            throw new AsnContentException("No unsigned attributes.");
        }

        // The identifier of the digest algorithm is asked for later: what cannot be read is no signer.
        var signer = new CmsSignerLayout(
            encoded,
            [.. fields.Take(SignedFields)],
            ReadAttributes(fields[3], most),
            unsigned,
            unsigned is null ? [] : ReadAttributes(unsigned, most));
        _ = signer.DigestAlgorithm;
        return signer;
    }

    /// <summary>
    /// The digest of the signed content the signed attributes hold.
    /// </summary>
    /// <returns>The digest, or <see langword="null"/> when there is not exactly one.</returns>
    public byte[]? MessageDigest()
    {
        if (SignedAttributes.Where(static a => a.Oid == CmsSignedAttributes.MessageDigestOid).ToList() is not [{ Values: [var value] }])
        {
            return null;
        }

        try
        {
            return new AsnReader(value.Encoded, AsnEncodingRules.BER).ReadOctetString();
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The same signer with one unsigned attribute more; every other byte but the lengths around it stays.
    /// </summary>
    /// <param name="attribute">The encoding of the attribute.</param>
    /// <returns>The encoding of the signer.</returns>
    public byte[] With(byte[] attribute)
    {
        var merged = CmsLayout.Merge([.. Attributes.Select(static a => a.Encoded)], [attribute]);
        var unsigned = Unsigned?.Around(merged) ?? BerValue.Write(BerValue.SecondContextTag, isIndefinite: false, merged);
        return Encoded.Around([.. Signed.Select(static f => f.Encoded), unsigned]);
    }

    /// <summary>
    /// Whether a tag is a context tag of a number.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <param name="number">The number.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsContext(Asn1Tag tag, int number) => tag.TagClass == TagClass.ContextSpecific && tag.TagValue == number;

    /// <summary>
    /// Reads a set of attributes.
    /// </summary>
    /// <param name="set">The set.</param>
    /// <param name="most">The most attributes, and the most values of one.</param>
    /// <returns>The attributes in the order of the file.</returns>
    /// <exception cref="AsnContentException">They cannot be read.</exception>
    private static List<CmsAttribute> ReadAttributes(BerValue set, int most)
    {
        var attributes = new List<CmsAttribute>();
        foreach (var attribute in BerValue.ReadAll(set.Content, most))
        {
            if (attribute.Tag != Asn1Tag.Sequence
                || BerValue.ReadAll(attribute.Content, 2) is not [var type, var values]
                || values.Tag != Asn1Tag.SetOf)
            {
                throw new AsnContentException("No attribute.");
            }

            attributes.Add(new CmsAttribute(attribute, new AsnReader(type.Encoded, AsnEncodingRules.BER).ReadObjectIdentifier(), type, BerValue.ReadAll(values.Content, most)));
        }

        return attributes;
    }
}

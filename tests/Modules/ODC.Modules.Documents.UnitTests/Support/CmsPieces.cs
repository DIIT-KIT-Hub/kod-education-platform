using System.Formats.Asn1;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// A CMS signed-data file taken apart and put together by the tests on their own, so that what the cabinet writes and computes is
/// compared with something it did not make itself.
/// </summary>
internal sealed class CmsPieces
{
    /// <summary>
    /// The tag of the certificates, and of the content's explicit tag.
    /// </summary>
    private static readonly Asn1Tag First = new(TagClass.ContextSpecific, 0, isConstructed: true);

    /// <summary>
    /// The tag of the revocation entries and of the unsigned attributes.
    /// </summary>
    private static readonly Asn1Tag Second = new(TagClass.ContextSpecific, 1, isConstructed: true);

    /// <summary>
    /// Gets or sets the version, the digest algorithms and the encapsulated content, whole.
    /// </summary>
    public List<byte[]> Head { get; set; } = [];

    /// <summary>
    /// Gets or sets the certificates.
    /// </summary>
    public List<byte[]> Certificates { get; set; } = [];

    /// <summary>
    /// Gets or sets the revocation entries.
    /// </summary>
    public List<byte[]> Revocation { get; set; } = [];

    /// <summary>
    /// Gets or sets the signers: the six signed fields and the unsigned attributes of each.
    /// </summary>
    public List<(List<byte[]> Fields, List<byte[]> Attributes)> Signers { get; set; } = [];

    /// <summary>
    /// Takes a file apart.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>Its pieces.</returns>
    public static CmsPieces Of(byte[] file)
    {
        var outer = new AsnReader(file, AsnEncodingRules.BER).ReadSequence();
        outer.ReadObjectIdentifier();
        var data = outer.ReadSequence(First).ReadSequence();
        var pieces = new CmsPieces { Head = [Next(data), Next(data), Next(data)] };
        if (data.PeekTag() == First)
        {
            pieces.Certificates = All(data.ReadSetOf(First));
        }

        if (data.PeekTag() == Second)
        {
            pieces.Revocation = All(data.ReadSetOf(Second));
        }

        var signers = data.ReadSetOf();
        while (signers.HasData)
        {
            var signer = signers.ReadSequence();
            List<byte[]> fields = [Next(signer), Next(signer), Next(signer), Next(signer), Next(signer), Next(signer)];
            pieces.Signers.Add((fields, signer.HasData ? All(signer.ReadSetOf(Second)) : []));
        }

        return pieces;
    }

    /// <summary>
    /// The identifier and the only value of an attribute.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The identifier, its encoding and the value.</returns>
    public static (string Oid, byte[] Type, byte[] Value) Attribute(byte[] attribute)
    {
        var reader = new AsnReader(attribute, AsnEncodingRules.BER).ReadSequence();
        var type = Next(reader);
        return (new AsnReader(type, AsnEncodingRules.BER).ReadObjectIdentifier(), type, Assert.Single(All(reader.ReadSetOf())));
    }

    /// <summary>
    /// Puts the file together.
    /// </summary>
    /// <param name="isIndefinite">Whether every wrapper gets an indefinite length.</param>
    /// <returns>The file.</returns>
    public byte[] Write(bool isIndefinite = false)
    {
        byte[] Wrap(byte tag, IEnumerable<byte[]> parts)
        {
            byte[] content = [.. parts.SelectMany(static p => p)];
            if (isIndefinite)
            {
                return [tag, 0x80, .. content, 0, 0];
            }

            // Three octets of length are enough for any file of the tests, and BER allows them for a short one.
            return [tag, 0x83, (byte)(content.Length >> 16), (byte)(content.Length >> 8), (byte)content.Length, .. content];
        }

        var signers = Signers.Select(s => Wrap(0x30, s.Attributes.Count == 0 ? s.Fields : [.. s.Fields, Wrap(0xA1, s.Attributes)])).ToList();
        List<byte[]> parts = [.. Head];
        if (Certificates.Count > 0)
        {
            parts.Add(Wrap(0xA0, Certificates));
        }

        if (Revocation.Count > 0)
        {
            parts.Add(Wrap(0xA1, Revocation));
        }

        parts.Add(Wrap(0x31, signers));
        byte[] type = [0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x07, 0x02];
        return Wrap(0x30, [type, Wrap(0xA0, [Wrap(0x30, parts)])]);
    }

    /// <summary>
    /// The next value as it is encoded.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The value.</returns>
    private static byte[] Next(AsnReader reader) => reader.ReadEncodedValue().ToArray();

    /// <summary>
    /// The values left, as they are encoded.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The values.</returns>
    private static List<byte[]> All(AsnReader reader)
    {
        var values = new List<byte[]>();
        while (reader.HasData)
        {
            values.Add(Next(reader));
        }

        return values;
    }
}

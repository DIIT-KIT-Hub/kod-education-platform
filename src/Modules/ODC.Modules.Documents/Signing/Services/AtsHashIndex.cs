using System.Formats.Asn1;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The index of what an archive time-stamp of a CAdES signature covers beside the signature itself (<c>ATSHashIndexV3</c>,
/// ETSI EN 319 122-1 §5.5.2): a digest of every certificate and revocation entry of the file and of every value of the
/// signer's unsigned attributes.
/// </summary>
/// <param name="Algorithm">The identifier of the digest's algorithm: that of the time-stamp's imprint.</param>
/// <param name="Certificates">The digests of the certificates.</param>
/// <param name="RevocationData">The digests of the revocation entries.</param>
/// <param name="Attributes">The digests of the values of the unsigned attributes, each with the attribute's type before it.</param>
internal sealed record AtsHashIndex(string Algorithm, IReadOnlyList<byte[]> Certificates, IReadOnlyList<byte[]> RevocationData, IReadOnlyList<byte[]> Attributes)
{
    /// <summary>
    /// The most digests of one list.
    /// </summary>
    private const int MaxDigests = 10_000;

    /// <summary>
    /// Reads an index, which the standard wants in DER.
    /// </summary>
    /// <param name="encoded">The value of the attribute.</param>
    /// <returns>The index, or <see langword="null"/> when it is none.</returns>
    public static AtsHashIndex? Read(ReadOnlyMemory<byte> encoded)
    {
        try
        {
            var reader = new AsnReader(encoded, AsnEncodingRules.DER);
            var index = reader.ReadSequence();
            reader.ThrowIfNotEmpty();
            var algorithm = index.ReadSequence().ReadObjectIdentifier();
            var certificates = ReadDigests(index);
            var revocationData = ReadDigests(index);
            var attributes = ReadDigests(index);
            index.ThrowIfNotEmpty();
            return new AtsHashIndex(algorithm, certificates, revocationData, attributes);
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the index in DER.
    /// </summary>
    /// <returns>The value of the attribute.</returns>
    public byte[] Encode()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(Algorithm);
            }

            foreach (var digests in new[] { Certificates, RevocationData, Attributes })
            {
                using (writer.PushSequence())
                {
                    foreach (var digest in digests)
                    {
                        writer.WriteOctetString(digest);
                    }
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// Reads a list of digests.
    /// </summary>
    /// <param name="index">The index, at the list.</param>
    /// <returns>The digests.</returns>
    /// <exception cref="AsnContentException">There are too many, or something else stands there.</exception>
    private static List<byte[]> ReadDigests(AsnReader index)
    {
        var list = index.ReadSequence();
        var digests = new List<byte[]>();
        while (list.HasData)
        {
            if (digests.Count == MaxDigests)
            {
                throw new AsnContentException("There are too many digests.");
            }

            digests.Add(list.ReadOctetString());
        }

        return digests;
    }
}

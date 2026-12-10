using System.Formats.Asn1;
using System.Security.Cryptography;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The parts of a CMS signed-data file as the file encodes them (RFC 5652 §5.1): the certificates, the revocation
/// entries and the signers, each with its whole encoding. What an appended file must keep of its previous version is
/// compared on these encodings (review H2): a signer's unsigned attributes are no part of its signature value.
/// </summary>
/// <param name="Certificates">The encodings of the certificates (<c>certificates [0]</c>).</param>
/// <param name="RevocationData">The encodings of the revocation entries (<c>crls [1]</c>).</param>
/// <param name="Signers">The encodings of the signers (<c>signerInfos</c>) in the order of the file.</param>
internal sealed record CmsParts(
    IReadOnlyList<ReadOnlyMemory<byte>> Certificates,
    IReadOnlyList<ReadOnlyMemory<byte>> RevocationData,
    IReadOnlyList<ReadOnlyMemory<byte>> Signers)
{
    /// <summary>
    /// The content type of signed data.
    /// </summary>
    private const string SignedDataType = "1.2.840.113549.1.7.2";

    /// <summary>
    /// Reads the parts of a CMS signed-data file (BER, as <see cref="System.Security.Cryptography.Pkcs.SignedCms"/>
    /// reads it).
    /// </summary>
    /// <param name="cms">The file.</param>
    /// <returns>The parts, or <see langword="null"/> when it is no signed data.</returns>
    public static CmsParts? Read(ReadOnlyMemory<byte> cms)
    {
        try
        {
            var contentInfo = new AsnReader(cms, AsnEncodingRules.BER).ReadSequence();
            if (contentInfo.ReadObjectIdentifier() != SignedDataType)
            {
                return null;
            }

            var signedData = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)).ReadSequence();
            signedData.ReadInteger();
            signedData.ReadSetOf(skipSortOrderValidation: true);
            signedData.ReadSequence();
            var certificates = Elements(signedData, 0);
            var revocationData = Elements(signedData, 1);
            var signers = new List<ReadOnlyMemory<byte>>();
            var set = signedData.ReadSetOf(skipSortOrderValidation: true);
            while (set.HasData)
            {
                signers.Add(set.ReadEncodedValue());
            }

            return new CmsParts(certificates, revocationData, signers);
        }
        catch (AsnContentException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The elements of an optional implicitly tagged set of signed data, when it is the next item.
    /// </summary>
    /// <param name="signedData">The reader of signed data.</param>
    /// <param name="tag">The context-specific tag of the set.</param>
    /// <returns>The encodings of its elements; none when the set is absent.</returns>
    private static List<ReadOnlyMemory<byte>> Elements(AsnReader signedData, int tag)
    {
        var elements = new List<ReadOnlyMemory<byte>>();
        var expected = new Asn1Tag(TagClass.ContextSpecific, tag, isConstructed: true);
        if (!signedData.HasData || !signedData.PeekTag().HasSameClassAndValue(expected))
        {
            return elements;
        }

        var set = signedData.ReadSetOf(skipSortOrderValidation: true, expectedTag: expected);
        while (set.HasData)
        {
            elements.Add(set.ReadEncodedValue());
        }

        return elements;
    }
}

using System.Formats.Asn1;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The archival form of CAdES (ETSI EN 319 122-1 §5.5): a time-stamp over a whole signature with everything needed to verify it,
/// as the unsigned attribute <c>archive-time-stamp-v3</c>. Here are its identifiers, the input of its imprint and the index
/// inside its token, which the construction (<see cref="CadesArchiveStamp"/>) and the check (<see cref="DocumentSignatureVerifier"/>)
/// share.
/// </summary>
internal static class CadesArchive
{
    /// <summary>
    /// The attribute <c>archive-time-stamp-v3</c>.
    /// </summary>
    public const string StampOid = "0.4.0.1733.2.4";

    /// <summary>
    /// The attribute <c>ats-hash-index-v3</c> of the time-stamp's token.
    /// </summary>
    public const string IndexOid = "0.4.0.19122.1.5";

    /// <summary>
    /// A countersignature: more of them may be added after an archive time-stamp.
    /// </summary>
    public const string CountersignatureOid = "1.2.840.113549.1.9.6";

    /// <summary>
    /// The format of a revocation entry that holds an OCSP answer (<c>id-ri-ocsp-response</c>, RFC 5940).
    /// </summary>
    public const string OcspResponseOid = "1.3.6.1.5.5.7.16.2";

    /// <summary>
    /// The most signers of a file with archive time-stamps: each has a time-stamp of its own.
    /// </summary>
    public const int MaxSigners = 100;

    /// <summary>
    /// The most archive time-stamps of one signer.
    /// </summary>
    public const int MaxStamps = 32;

    /// <summary>
    /// The attributes of the earlier archival forms (ETSI TS 101 733): the archive time-stamp of the first and of the second form,
    /// and <c>long-term-validation</c>. A file that has one must not get anything into its certificates and revocation entries.
    /// </summary>
    private static readonly string[] OlderForms = ["1.2.840.113549.1.9.16.2.27", "1.2.840.113549.1.9.16.2.48", "0.4.0.1733.2.2"];

    /// <summary>
    /// The earlier forms of the index: the first and the second.
    /// </summary>
    private static readonly string[] OlderIndexes = ["0.4.0.1733.2.5", "0.4.0.19122.1.4"];

    /// <summary>
    /// Whether an attribute is of an earlier archival form.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsOlderForm(CmsAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        return Array.IndexOf(OlderForms, attribute.Oid) >= 0;
    }

    /// <summary>
    /// What an archive time-stamp stamps (§5.5.3), every part in the very bytes of the file: the type of the content, the digest
    /// of the signed data, the signer's fields from the version to the signature, the index.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="signer">The signer.</param>
    /// <param name="dataDigest">The digest of the signed data, of the algorithm of the time-stamp's imprint.</param>
    /// <param name="index">The encoding of the index.</param>
    /// <returns>The bytes whose digest is the imprint.</returns>
    public static byte[] InputOf(CmsLayout file, CmsSignerLayout signer, byte[] dataDigest, ReadOnlyMemory<byte> index)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(signer);
        using var input = new MemoryStream();
        input.Write(file.EncapsulatedType.Encoded.Span);
        input.Write(dataDigest);
        foreach (var field in signer.Signed)
        {
            input.Write(field.Encoded.Span);
        }

        input.Write(index.Span);
        return input.ToArray();
    }

    /// <summary>
    /// Finds the index inside the token of an archive time-stamp.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="isOlder">Whether the token has only an index of an earlier form, which is not computed here.</param>
    /// <returns>The index with its encoding, or <see langword="null"/> when there is not exactly one of this form.</returns>
    public static (AtsHashIndex Index, ReadOnlyMemory<byte> Encoded)? IndexIn(ReadOnlyMemory<byte> token, out bool isOlder)
    {
        isOlder = false;
        if (CmsLayout.Read(token) is not { Signers: [var signer] })
        {
            return null;
        }

        var indexes = signer.Attributes.Where(static a => a.Oid == IndexOid).ToList();
        if (indexes is [{ Values: [var value] }] && AtsHashIndex.Read(value.Encoded) is { } index)
        {
            return (index, value.Encoded);
        }

        isOlder = indexes.Count == 0 && signer.Attributes.Any(static a => Array.IndexOf(OlderIndexes, a.Oid) >= 0);
        return null;
    }

    /// <summary>
    /// The revocation list or the OCSP answer a revocation entry of a file holds.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The encoding, or <see langword="null"/> when it is of another format.</returns>
    public static byte[]? RevocationIn(BerValue entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Tag == Asn1Tag.Sequence)
        {
            return entry.Encoded.ToArray();
        }

        if (entry.Tag != new Asn1Tag(TagClass.ContextSpecific, 1, isConstructed: true))
        {
            return null;
        }

        try
        {
            var other = new AsnReader(entry.Content, AsnEncodingRules.BER);
            return other.ReadObjectIdentifier() is OcspResponseOid or OcspAnswer.BasicOid ? other.ReadEncodedValue().ToArray() : null;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes an object identifier.
    /// </summary>
    /// <param name="oid">The identifier.</param>
    /// <returns>Its encoding.</returns>
    public static byte[] EncodeOid(string oid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteObjectIdentifier(oid);
        return writer.Encode();
    }

    /// <summary>
    /// Writes an attribute of one value, which is taken as it is.
    /// </summary>
    /// <param name="oid">The attribute.</param>
    /// <param name="value">The value.</param>
    /// <returns>The encoding of the attribute.</returns>
    public static byte[] EncodeAttribute(string oid, byte[] value)
        => BerValue.Write(BerValue.SequenceTag, isIndefinite: false, [EncodeOid(oid), BerValue.Write(BerValue.SetTag, isIndefinite: false, [value])]);
}

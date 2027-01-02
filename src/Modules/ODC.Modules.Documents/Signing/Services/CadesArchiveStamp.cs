using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Puts an archive time-stamp on every signature of a CAdES file (ETSI EN 319 122-1 §5.5): first the validation data into the
/// file's certificates and revocation entries, then for each signer an <c>archive-time-stamp-v3</c> over the signature and all of
/// that. A file that has archive time-stamps already gets another one, which covers them.
/// <para>
/// Nothing that stands in the file is decoded and written again: additions are put between the bytes (<see cref="CmsLayout"/>), and
/// the result is compared with the file before it is given back (<see cref="CmsAddition"/>). The version of the signed data
/// becomes 5 with the first OCSP answer among the revocation entries, as RFC 5652 §5.1 prescribes, and the digest's algorithm
/// joins those the file names, as the standard advises: neither is covered by a signature or a time-stamp.
/// </para>
/// <para>
/// It verifies no signature: the file, the data to add and the authority of the time-stamps are the caller's to judge, before
/// and after (<see cref="ICadesCopyVerifier"/>).
/// </para>
/// </summary>
internal static class CadesArchiveStamp
{
    /// <summary>
    /// The version of signed data with revocation entries of another format, encoded.
    /// </summary>
    private static readonly byte[] RaisedVersion = [0x02, 0x01, CmsLayout.OtherRevocationVersion];

    /// <summary>
    /// Adds the archive time-stamps.
    /// </summary>
    /// <param name="signature">The CAdES file.</param>
    /// <param name="document">The signed document; required when the signature is detached.</param>
    /// <param name="material">The validation data to add.</param>
    /// <param name="digest">The digest of the index and of the time-stamps.</param>
    /// <param name="stampAsync">Gives an RFC 3161 token (DER) of a digest of that algorithm, or <see langword="null"/> when there is none;
    /// it is asked once for every signer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file with the time-stamps, or why there is none.</returns>
    public static async Task<CadesArchiveResult> AddAsync(
        ReadOnlyMemory<byte> signature,
        ReadOnlyMemory<byte>? document,
        CadesArchiveMaterial material,
        ArchiveDigest digest,
        Func<byte[], CancellationToken, Task<byte[]?>> stampAsync,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(digest);
        ArgumentNullException.ThrowIfNull(stampAsync);
        if (CmsLayout.Read(signature) is not { HasTrailingData: false, Signers.Count: > 0 } original)
        {
            return CadesArchiveResult.Refused(CadesArchiveRefusal.Unreadable);
        }

        if (RefusalOf(original) is { } refusal)
        {
            return CadesArchiveResult.Refused(refusal);
        }

        if ((original.Content ?? document) is not { } data)
        {
            return CadesArchiveResult.Refused(CadesArchiveRefusal.DocumentMissing);
        }

        if (document is { } given && !given.Span.SequenceEqual(data.Span))
        {
            return CadesArchiveResult.Refused(CadesArchiveRefusal.OtherDocument);
        }

        if (!await SignAsync(original, data, digest, cancellationToken))
        {
            return CadesArchiveResult.Refused(CadesArchiveRefusal.OtherDocument);
        }

        if (Extend(original, material, digest.Oid) is not { } extended)
        {
            return CadesArchiveResult.Refused(CadesArchiveRefusal.MaterialInvalid);
        }

        var signers = new List<byte[]>();
        CadesArchiveHashes? hashes = null;
        foreach (var signer in extended.Signers)
        {
            hashes = await CadesArchiveHashes.OfAsync(extended, signer, data, digest, hashes, cancellationToken);
            if (hashes is null)
            {
                return CadesArchiveResult.Refused(CadesArchiveRefusal.DigestUnavailable);
            }

            var index = hashes.ToIndex().Encode();
            if (await digest.HashAsync(CadesArchive.InputOf(extended, signer, hashes.Data, index), cancellationToken) is not { } imprint)
            {
                return CadesArchiveResult.Refused(CadesArchiveRefusal.DigestUnavailable);
            }

            if (await stampAsync(imprint, cancellationToken) is not { } token)
            {
                return CadesArchiveResult.Refused(CadesArchiveRefusal.StampUnavailable);
            }

            if (WithIndex(token, digest.Oid, imprint, index) is not { } indexed)
            {
                return CadesArchiveResult.Refused(CadesArchiveRefusal.StampInvalid);
            }

            signers.Add(signer.With(CadesArchive.EncodeAttribute(CadesArchive.StampOid, indexed)));
        }

        var file = extended.WithSigners(signers);
        return CmsAddition.Between(signature, file) is { } addition
            ? new CadesArchiveResult(file, null, addition)
            : throw new InvalidOperationException("The file with archive time-stamps does not hold the original byte for byte.");
    }

    /// <summary>
    /// The whole OCSP answer (<c>OCSPResponse</c>) of one that may be basic.
    /// </summary>
    /// <param name="answer">The answer, whole or basic.</param>
    /// <returns>The whole one, or <see langword="null"/> when it is no successful answer.</returns>
    public static byte[]? WholeAnswerOf(byte[] answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (!IsWhole(answer) || OcspAnswer.Read(answer) is null)
        {
            return null;
        }

        return new AsnReader(answer, AsnEncodingRules.BER).ReadSequence().PeekTag().HasSameClassAndValue(Asn1Tag.Enumerated) ? answer : Successful(answer);
    }

    /// <summary>
    /// Whether bytes are a certificate and nothing after it.
    /// </summary>
    /// <param name="encoded">The bytes.</param>
    /// <returns>Whether they are.</returns>
    public static bool IsCertificate(byte[] encoded)
    {
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(encoded);
            return certificate.RawData.AsSpan().SequenceEqual(encoded);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether bytes are a revocation list and nothing after it.
    /// </summary>
    /// <param name="encoded">The bytes.</param>
    /// <returns>Whether they are.</returns>
    public static bool IsRevocationList(byte[] encoded) => IsWhole(encoded) && RevocationList.Read(encoded) is not null;

    /// <summary>
    /// Why a file may get no archive time-stamps at all.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    private static CadesArchiveRefusal? RefusalOf(CmsLayout file)
    {
        if (file.Signers.Count > CadesArchive.MaxSigners || file.Signers.Any(static s => s.Attributes.Count(static a => a.Oid == CadesArchive.StampOid) >= CadesArchive.MaxStamps))
        {
            return CadesArchiveRefusal.TooMany;
        }

        return file.Signers.Any(static s => s.Attributes.Any(CadesArchive.IsOlderForm)) ? CadesArchiveRefusal.OlderForm : null;
    }

    /// <summary>
    /// Whether the signatures sign the data, as far as the digests known here tell: of a national one only when it is that of
    /// the time-stamps.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="data">The data.</param>
    /// <param name="digest">The digest of the time-stamps.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether no digest says otherwise.</returns>
    private static async Task<bool> SignAsync(CmsLayout file, ReadOnlyMemory<byte> data, ArchiveDigest digest, CancellationToken cancellationToken)
    {
        foreach (var signers in file.Signers.GroupBy(static s => s.DigestAlgorithm, StringComparer.Ordinal))
        {
            var known = signers.Key == digest.Oid ? digest : ArchiveDigest.Sha2(signers.Key);
            if (known is not null && await known.HashAsync(data, cancellationToken) is { } hash
                && !signers.All(s => s.MessageDigest() is { } signed && CryptographicOperations.FixedTimeEquals(signed, hash)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Puts the validation data into a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="material">The data.</param>
    /// <param name="digestOid">The identifier of the time-stamps' digest.</param>
    /// <returns>The file, or <see langword="null"/> when any of the data cannot be read.</returns>
    private static CmsLayout? Extend(CmsLayout file, CadesArchiveMaterial material, string digestOid)
    {
        var answers = material.OcspAnswers.Select(static a => RevocationEntryOf(a)).ToList();
        if (!material.Certificates.All(IsCertificate) || !material.RevocationLists.All(IsRevocationList) || answers.Contains(null))
        {
            return null;
        }

        var certificates = Missing(material.Certificates, file.Certificates);
        var revocationData = Missing([.. material.RevocationLists, .. answers.OfType<byte[]>()], file.RevocationData);
        var needsVersion = revocationData.Exists(static r => r[0] == BerValue.SecondContextTag) && file.VersionNumber() is < CmsLayout.OtherRevocationVersion;
        List<byte[]> algorithms = file.NamesDigest(digestOid) ? [] : [BerValue.Write(BerValue.SequenceTag, isIndefinite: false, [CadesArchive.EncodeOid(digestOid)])];
        return CmsLayout.Read(file.With(needsVersion ? RaisedVersion : null, algorithms, certificates, revocationData));
    }

    /// <summary>
    /// The encodings a set does not have yet, each once.
    /// </summary>
    /// <param name="wanted">The encodings.</param>
    /// <param name="present">The set.</param>
    /// <returns>The missing ones.</returns>
    private static List<byte[]> Missing(IReadOnlyList<byte[]> wanted, IReadOnlyList<BerValue> present)
    {
        var known = present.Select(static p => Convert.ToHexString(p.Encoded.Span)).ToHashSet(StringComparer.Ordinal);
        return [.. wanted.Where(w => known.Add(Convert.ToHexString(w)))];
    }

    /// <summary>
    /// Whether bytes are one sequence and nothing after it.
    /// </summary>
    /// <param name="encoded">The bytes.</param>
    /// <returns>Whether they are.</returns>
    private static bool IsWhole(byte[] encoded)
        => AsnDecoder.TryReadEncodedValue(encoded, AsnEncodingRules.BER, out var tag, out _, out _, out var consumed) && tag == Asn1Tag.Sequence && consumed == encoded.Length;

    /// <summary>
    /// The revocation entry of an OCSP answer (RFC 5940 §2.1): the whole answer, which is written around a basic one.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The entry, or <see langword="null"/> when it is no successful answer.</returns>
    private static byte[]? RevocationEntryOf(byte[] answer)
    {
        if (WholeAnswerOf(answer) is not { } response)
        {
            return null;
        }

        return BerValue.Write(BerValue.SecondContextTag, isIndefinite: false, [CadesArchive.EncodeOid(CadesArchive.OcspResponseOid), response]);
    }

    /// <summary>
    /// Writes a whole OCSP answer (<c>OCSPResponse</c>, RFC 6960 §4.2.1) around a basic one, whose bytes stay.
    /// </summary>
    /// <param name="basic">The basic answer.</param>
    /// <returns>The whole one.</returns>
    private static byte[] Successful(byte[] basic)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            // The status "successful", then the bytes of the answer with their type.
            writer.WriteEncodedValue([0x0A, 0x01, 0x00]);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(OcspAnswer.BasicOid);
                writer.WriteOctetString(basic);
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// Puts the index into the unsigned attributes of a token, whose other bytes stay.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="algorithm">The digest it must be of.</param>
    /// <param name="imprint">The digest it must stamp.</param>
    /// <param name="index">The encoding of the index.</param>
    /// <returns>The token, or <see langword="null"/> when it is not one of that digest or has an index already.</returns>
    private static byte[]? WithIndex(byte[] token, string algorithm, byte[] imprint, byte[] index)
    {
        if (TimeStampTokens.StatedImprintOf(token) is not { } stated || stated.Algorithm != algorithm || !stated.Digest.AsSpan().SequenceEqual(imprint)
            || CmsLayout.Read(token) is not { HasTrailingData: false, Signers: [var signer] } layout
            || signer.Attributes.Any(static a => a.Oid == CadesArchive.IndexOid))
        {
            return null;
        }

        return layout.WithSigners([signer.With(CadesArchive.EncodeAttribute(CadesArchive.IndexOid, index))]);
    }
}

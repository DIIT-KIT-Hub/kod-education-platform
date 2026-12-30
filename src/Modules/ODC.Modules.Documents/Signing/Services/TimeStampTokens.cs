using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies RFC 3161 time-stamp tokens of SHA-2 (<see cref="Verify"/>), and reads those of the national algorithms apart for a
/// verifier that knows only detached signatures (the IIT library): the token is a CMS SignedData whose content is the
/// <c>TSTInfo</c>; without the content it is a detached signature of those bytes, made by the time-stamping authority.
/// </summary>
internal static class TimeStampTokens
{
    /// <summary>
    /// The content type of a time-stamp token (<c>id-ct-TSTInfo</c>).
    /// </summary>
    public const string TstInfoOid = "1.2.840.113549.1.9.16.1.4";

    /// <summary>
    /// The extended key usage of a time-stamping authority (<c>id-kp-timeStamping</c>).
    /// </summary>
    private const string TimeStampingUsageOid = "1.3.6.1.5.5.7.3.8";

    /// <summary>
    /// Tells whether a token is signed or hashed with a national algorithm (only the IIT library verifies it).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether it is, or <see langword="null"/> when it is no token.</returns>
    public static bool? IsNational(byte[] token)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            if (cms.ContentInfo.ContentType.Value != TstInfoOid || cms.SignerInfos.Count != 1
                || !Rfc3161TimestampTokenInfo.TryDecode(cms.ContentInfo.Content, out var info, out _))
            {
                return null;
            }

            var signer = cms.SignerInfos[0];
            return SignatureAlgorithms.IsNational(signer.DigestAlgorithm.Value) || SignatureAlgorithms.IsNational(signer.SignatureAlgorithm.Value) || SignatureAlgorithms.IsNational(info.HashAlgorithmId.Value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The time a token states (<c>genTime</c> of its <c>TSTInfo</c>), read without verifying anything: only for a token
    /// already verified.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The time, or <see langword="null"/> when it is no token.</returns>
    public static DateTimeOffset? TimeOf(byte[] token)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            return cms.ContentInfo.ContentType.Value == TstInfoOid && Rfc3161TimestampTokenInfo.TryDecode(cms.ContentInfo.Content, out var info, out _)
                ? info.Timestamp
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Splits a token into its content (the DER of the <c>TSTInfo</c>) and the token without it, carrying no
    /// certificate but the authority's.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="candidates">Certificates the authority's may be among besides the token's own (the trust list).</param>
    /// <returns>The parts, or <see langword="null"/> when the token cannot be read or its authority is not found.</returns>
    public static (byte[] Detached, byte[] Content, X509Certificate2 Authority)? Detach(byte[] token, X509Certificate2Collection candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        try
        {
            var (detached, content) = WithoutContent(token);
            var cms = new SignedCms(new ContentInfo(new Oid(TstInfoOid), content), detached: true);
            cms.Decode(detached);
            if (cms.SignerInfos.Count != 1)
            {
                return null;
            }

            var signer = cms.SignerInfos[0];
            var authority = signer.Certificate
                ?? cms.Certificates.Cast<X509Certificate2>().Concat(candidates.Cast<X509Certificate2>()).FirstOrDefault(c => Identifies(signer.SignerIdentifier, c));
            if (authority is null)
            {
                return null;
            }

            foreach (var certificate in cms.Certificates.Cast<X509Certificate2>().ToList())
            {
                cms.RemoveCertificate(certificate);
            }

            cms.AddCertificate(authority);
            return (cms.Encode(), content, authority);
        }
        catch (Exception exception) when (exception is CryptographicException or AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Verifies a token of SHA-2 with an RSA or ECDSA key (RFC 3161 §2.4.2, RFC 5816): one signer with its certificate, which the
    /// signed attributes name; the token's own signature, made with the key of that certificate; digests and a key the server accepts
    /// (<see cref="SignatureAlgorithms"/>); a time within the validity of that certificate; and its imprint over the bytes it
    /// stamps. It does what <see cref="Rfc3161TimestampToken"/> does but for one thing: .NET also refuses a token whose
    /// authority's extended key usage is not marked critical, and so the time-stamps of providers whose certificates stand in the
    /// trust list exactly so (review R3-C01). Whether the certificate may issue time-stamps at all is
    /// <see cref="MayStamp"/>'s to tell, once the trust list is at hand.
    /// <para>
    /// A token need not carry the certificate of its service (review R3-D02): RFC 3161 §2.4.1 has the service leave it out
    /// unless the request asks for it, and the provider's library does not ask. The certificate is then looked for among
    /// those of the trust list, as for a token of the national algorithms (<see cref="Detach"/>): the one the token's
    /// signer identifier names and its signed attributes name too. Everything else is asked of it as of a carried one,
    /// and the token's signature is verified with that very certificate.
    /// </para>
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="covered">The bytes it must stamp, or <see langword="null"/> when the caller cannot rebuild them (an archive
    /// time-stamp): the token's own signature is verified then, not what it stamps.</param>
    /// <param name="listed">The certificates of the trust list, among which the service's is looked for when the token
    /// carries none; <see langword="null"/> where only a token with its certificate is taken.</param>
    /// <returns>The time-stamp, or <see langword="null"/> when the token is no valid one of those bytes.</returns>
    public static TimeStamp? Verify(byte[] token, byte[]? covered, X509Certificate2Collection? listed = null)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Read(token, (oid, imprint) => covered is null || CryptographicOperations.FixedTimeEquals(ImprintOf(oid, covered), imprint.Span), listed);
    }

    /// <summary>
    /// Verifies a token like <see cref="Verify"/>, of a digest computed by the caller (the root of a hash tree).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="digestOid">The identifier of the digest's algorithm.</param>
    /// <param name="digest">The digest it must stamp.</param>
    /// <param name="listed">The certificates of the trust list, among which the service's is looked for when the token
    /// carries none; <see langword="null"/> where only a token with its certificate is taken.</param>
    /// <returns>The time-stamp, or <see langword="null"/> when the token is no valid one of that digest.</returns>
    public static TimeStamp? VerifyImprint(byte[] token, string digestOid, byte[] digest, X509Certificate2Collection? listed = null)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(digest);
        return Read(token, (oid, imprint) => string.Equals(oid, digestOid, StringComparison.Ordinal) && CryptographicOperations.FixedTimeEquals(digest, imprint.Span), listed);
    }

    /// <summary>
    /// Tells whether a token of SHA-2 carries no certificate of the service that signed it (review R3-D02): one
    /// <see cref="Verify"/> reads only with the trust list at hand.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether it is such a token.</returns>
    public static bool IsBare(byte[] token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (IsNational(token) != false)
        {
            return false;
        }

        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            return cms.SignerInfos.Count == 1 && cms.SignerInfos[0].Certificate is null;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Tells whether a token that carries no certificate of its service (<see cref="IsBare"/>) is one of a service of the
    /// trust list: one of its certificates is the one the token's signer identifier and signed attributes name. Nothing
    /// is verified: it only tells a token of a service nobody knows, which signing again does not change, from one that
    /// is broken.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsOfListedService(byte[] token, X509Certificate2Collection listed)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(listed);
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            return cms.SignerInfos.Count == 1 && ListedAuthorityOf(cms.SignerInfos[0], listed) is not null;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// The certificate of the service that signed a token, read without verifying anything: only for a token already verified. One
    /// that carries none (<see cref="IsBare"/>) is looked for where the verifier found it: in the trust list, then
    /// among the certificates carried beside the token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <param name="carried">The certificates carried beside the token.</param>
    /// <returns>The certificate, or <see langword="null"/> when it is no token of one signer or nothing holds its certificate.</returns>
    public static X509Certificate2? AuthorityOf(byte[] token, X509Certificate2Collection listed, X509Certificate2Collection carried)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentNullException.ThrowIfNull(carried);
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            if (cms.SignerInfos.Count != 1)
            {
                return null;
            }

            var signer = cms.SignerInfos[0];
            if (signer.Certificate is { } own)
            {
                return own;
            }

            // Only the provider's library compares a national digest that names the certificate: the identifier decides, as there.
            X509Certificate2Collection candidates = [.. listed, .. carried];
            return IsNational(token) == true ? Detach(token, candidates)?.Authority : ListedAuthorityOf(signer, candidates);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The imprint a token states, read without verifying anything.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The identifier of the digest's algorithm and the digest, or <see langword="null"/> when it is no token.</returns>
    public static (string Algorithm, byte[] Digest)? StatedImprintOf(byte[] token)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            if (cms.ContentInfo.ContentType.Value != TstInfoOid
                || !Rfc3161TimestampTokenInfo.TryDecode(cms.ContentInfo.Content, out var info, out _)
                || info.HashAlgorithmId.Value is not { } algorithm)
            {
                return null;
            }

            return (algorithm, info.GetMessageHash().ToArray());
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The nonce a token repeats from its request, read without verifying anything.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The nonce, or <see langword="null"/> when there is none or it is no token.</returns>
    public static ReadOnlyMemory<byte>? NonceOf(byte[] token)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            return cms.ContentInfo.ContentType.Value == TstInfoOid && Rfc3161TimestampTokenInfo.TryDecode(cms.ContentInfo.Content, out var info, out _)
                ? info.GetNonce()
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Tells whether a certificate is one of a time-stamping authority: its extended key usages hold that of time-stamping
    /// (<c>id-kp-timeStamping</c>). RFC 3161 §2.3 wants it to be the only one, but accredited providers have certificates of
    /// the trust list that name another beside it (review R3-C01).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsTimeStamping(X509Certificate2 certificate) => UsagesOf(certificate) is { } usages && IsTimeStamping(usages);

    /// <summary>
    /// Tells whether the authority of a token the server verified (<see cref="Verify"/>) may issue time-stamps: a time-stamping
    /// certificate that stands in the trust list itself, byte for byte — the list then vouches for its purpose, however the
    /// provider wrote the extension —, or one a listed authority issued whose extended key usage is critical, as RFC 3161
    /// §2.3 asks (review R3-C01).
    /// </summary>
    /// <param name="authority">The certificate that signed the token.</param>
    /// <param name="listed">Whether the trust list holds that very certificate.</param>
    /// <returns>Whether it may.</returns>
    public static bool MayStamp(X509Certificate2 authority, bool listed) => UsagesOf(authority) is { } usages && IsTimeStamping(usages) && (listed || usages.Critical);

    /// <summary>
    /// Verifies a token of whatever its imprint is asked to be.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="isExpected">Whether an imprint, with the identifier of its digest, is the one asked for.</param>
    /// <param name="listed">The certificates of the trust list for a token that carries none of its service, or
    /// <see langword="null"/>.</param>
    /// <returns>The time-stamp, or <see langword="null"/> when the token is not valid.</returns>
    private static TimeStamp? Read(byte[] token, Func<string?, ReadOnlyMemory<byte>, bool> isExpected, X509Certificate2Collection? listed)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            if (cms.ContentInfo.ContentType.Value != TstInfoOid || cms.SignerInfos.Count != 1
                || !Rfc3161TimestampTokenInfo.TryDecode(cms.ContentInfo.Content, out var info, out _))
            {
                return null;
            }

            // A token without the certificate of its service is one of the listed certificate its signer identifier and its
            // signed attributes both name (review R3-D02); a certificate the token carries is never replaced by a listed one.
            var signer = cms.SignerInfos[0];
            var authority = signer.Certificate ?? (listed is null ? null : ListedAuthorityOf(signer, listed));
            if (authority is null
                || info.Timestamp < new DateTimeOffset(authority.NotBefore) || info.Timestamp > new DateTimeOffset(authority.NotAfter)
                || !SignatureAlgorithms.IsSha2(signer.DigestAlgorithm.Value) || !SignatureAlgorithms.IsSha2(info.HashAlgorithmId.Value)
                || !SignatureAlgorithms.IsKey(authority)
                || !CmsSignedAttributes.NameAuthority(signer, authority)
                || !isExpected(info.HashAlgorithmId.Value, info.GetMessageHash()))
            {
                return null;
            }

            // The store holds that certificate alone: the signature is verified with its key, whichever way it was found.
            signer.CheckSignature(new X509Certificate2Collection(authority), verifySignatureOnly: true);
            return new TimeStamp(info.Timestamp, authority, cms.Certificates);
        }
        catch (CryptographicException)
        {
            // No token, a signature that does not match, or an algorithm .NET does not know.
            return null;
        }
    }

    /// <summary>
    /// The certificate of the trust list that a token without a certificate of its service names as that service's: by
    /// its signer identifier and by its signed attributes, which the service signed.
    /// </summary>
    /// <param name="signer">The signer of the token.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>The certificate, or <see langword="null"/> when the list holds none.</returns>
    private static X509Certificate2? ListedAuthorityOf(SignerInfo signer, X509Certificate2Collection listed)
        => listed.Cast<X509Certificate2>().FirstOrDefault(c => Identifies(signer.SignerIdentifier, c) && CmsSignedAttributes.NameAuthority(signer, c));

    /// <summary>
    /// The extended key usages of a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The extension, or <see langword="null"/> when there is none or more than one (RFC 5280 §4.2 allows one).</returns>
    private static X509EnhancedKeyUsageExtension? UsagesOf(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().ToList() is [var only] ? only : null;
    }

    /// <summary>
    /// Whether extended key usages hold that of time-stamping.
    /// </summary>
    /// <param name="usages">The usages.</param>
    /// <returns>Whether they do.</returns>
    private static bool IsTimeStamping(X509EnhancedKeyUsageExtension usages) => usages.EnhancedKeyUsages.Cast<Oid>().Any(static u => u.Value == TimeStampingUsageOid);

    /// <summary>
    /// The SHA-2 digest of the bytes a token stamps.
    /// </summary>
    /// <param name="oid">The digest's identifier.</param>
    /// <param name="data">The bytes.</param>
    /// <returns>The digest, or nothing for another algorithm.</returns>
    private static byte[] ImprintOf(string? oid, byte[] data) => oid switch
    {
        Oids.Sha256 => SHA256.HashData(data),
        Oids.Sha384 => SHA384.HashData(data),
        Oids.Sha512 => SHA512.HashData(data),
        _ => [],
    };

    /// <summary>
    /// Tells whether a signer identifier names a certificate.
    /// </summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    private static bool Identifies(SubjectIdentifier identifier, X509Certificate2 certificate) => identifier.Type switch
    {
        SubjectIdentifierType.IssuerAndSerialNumber when identifier.Value is X509IssuerSerial name
            => string.Equals(name.SerialNumber, certificate.SerialNumber, StringComparison.OrdinalIgnoreCase)
                && string.Equals(name.IssuerName, certificate.Issuer, StringComparison.Ordinal),
        SubjectIdentifierType.SubjectKeyIdentifier when identifier.Value is string key
            => certificate.Extensions.OfType<X509SubjectKeyIdentifierExtension>().FirstOrDefault() is { SubjectKeyIdentifier: { } own }
                && string.Equals(own, key, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <summary>
    /// Writes the token again without its encapsulated content (<c>eContent</c>), and returns that content.
    /// </summary>
    /// <param name="token">The token (BER or DER).</param>
    /// <returns>The token without the content and the content.</returns>
    private static (byte[] Detached, byte[] Content) WithoutContent(byte[] token)
    {
        var outer = new AsnReader(token, AsnEncodingRules.BER).ReadSequence();
        var contentType = outer.ReadObjectIdentifier();
        var signedData = outer.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        var version = signedData.ReadEncodedValue();
        var digests = signedData.ReadEncodedValue();
        var encapsulated = signedData.ReadSequence();
        var eContentType = encapsulated.ReadObjectIdentifier();
        var content = encapsulated.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadOctetString();
        if (contentType != Oids.SignedData || eContentType != TstInfoOid || encapsulated.HasData)
        {
            throw new CryptographicException("No time-stamp token.");
        }

        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(contentType);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
            using (writer.PushSequence())
            {
                writer.WriteEncodedValue(version.Span);
                writer.WriteEncodedValue(digests.Span);
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(eContentType);
                }

                while (signedData.HasData)
                {
                    writer.WriteEncodedValue(signedData.ReadEncodedValue().Span);
                }
            }
        }

        return (writer.Encode(), content);
    }
}

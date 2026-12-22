using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Reads RFC 3161 time-stamp tokens apart for a verifier that knows only detached signatures (the IIT library): the
/// token is a CMS SignedData whose content is the <c>TSTInfo</c>; without the content it is a detached signature of
/// those bytes, made by the time-stamping authority.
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
    /// The prefix of the national algorithms' identifiers (ДСТУ 4145, ГОСТ 34.311, ДСТУ 7564).
    /// </summary>
    private const string NationalPrefix = "1.2.804.2.1.1.1.1.";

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
            return IsNationalOid(signer.DigestAlgorithm.Value) || IsNationalOid(signer.SignatureAlgorithm.Value) || IsNationalOid(info.HashAlgorithmId.Value);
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
    /// Tells whether a certificate may issue time-stamps: the extended key usage of a time-stamping authority, and only
    /// that one (RFC 3161 §2.3).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it may.</returns>
    public static bool IsTimeStamping(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault() is { } usage
            && usage.EnhancedKeyUsages.Count == 1 && usage.EnhancedKeyUsages[0].Value == TimeStampingUsageOid;
    }

    /// <summary>
    /// Tells whether a token .NET verified was made with the digests and a key the server accepts
    /// (<see cref="SignatureAlgorithms"/>).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="authority">The authority's certificate.</param>
    /// <returns>Whether it was.</returns>
    public static bool IsStrong(Rfc3161TimestampToken token, X509Certificate2 authority)
    {
        ArgumentNullException.ThrowIfNull(token);
        return SignatureAlgorithms.IsDigest(token.TokenInfo.HashAlgorithmId.Value)
            && SignatureAlgorithms.IsDigest(token.AsSignedCms().SignerInfos[0].DigestAlgorithm.Value)
            && SignatureAlgorithms.IsKey(authority);
    }

    /// <summary>
    /// Tells whether an algorithm identifier is a national one.
    /// </summary>
    /// <param name="oid">The identifier.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsNationalOid(string? oid) => oid?.StartsWith(NationalPrefix, StringComparison.Ordinal) == true;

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
        if (contentType != "1.2.840.113549.1.7.2" || eContentType != TstInfoOid || encapsulated.HasData)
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

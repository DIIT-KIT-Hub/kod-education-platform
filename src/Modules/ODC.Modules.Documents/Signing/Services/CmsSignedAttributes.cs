using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The signed attributes every CAdES (and PAdES) signature has, as the standard has them (RFC 5652 §11, ETSI EN 319 122-1 §5;
/// audit SIG-06): the content type of plain data, once; the digest, once; the signing time at most once; and the
/// signing certificate (<c>signing-certificate-v2</c>), once, whose first digest is of the signer's certificate, so
/// a signature never passes for that of another certificate with the same key. A value that stands twice could
/// be read one way here and another way by another verifier.
/// </summary>
internal static class CmsSignedAttributes
{
    /// <summary>
    /// The message-digest attribute.
    /// </summary>
    public const string MessageDigestOid = "1.2.840.113549.1.9.4";

    /// <summary>
    /// The signing-time attribute.
    /// </summary>
    public const string SigningTimeOid = "1.2.840.113549.1.9.5";

    /// <summary>
    /// The content-type attribute.
    /// </summary>
    private const string ContentTypeOid = "1.2.840.113549.1.9.3";

    /// <summary>
    /// The content type of plain data.
    /// </summary>
    private const string DataOid = "1.2.840.113549.1.7.1";

    /// <summary>
    /// The signing-certificate-v2 attribute.
    /// </summary>
    private const string SigningCertificateOid = "1.2.840.113549.1.9.16.2.47";

    /// <summary>
    /// The first signing-certificate attribute, which names the certificate by its SHA-1 (RFC 2634 §5.4): the older time-stamping
    /// services still write it.
    /// </summary>
    private const string FirstSigningCertificateOid = "1.2.840.113549.1.9.16.2.12";

    /// <summary>
    /// SHA-1, the digest of the first signing-certificate attribute.
    /// </summary>
    private const string Sha1Oid = "1.3.14.3.2.26";

    /// <summary>
    /// Whether the signed attributes of a signer are those of a CAdES signature by its certificate.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="certificate">Its certificate.</param>
    /// <param name="left">The digest of the certificate the attributes give when it is of the national algorithms, which .NET
    /// does not compute: the certificate is named only once the provider's library compared it (review R3-C03).</param>
    /// <returns>Whether they are.</returns>
    public static bool AreSound(SignerInfo signer, X509Certificate2 certificate, out CertificateDigest? left)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(certificate);
        left = null;
        try
        {
            return Values(signer, ContentTypeOid) is [var type]
                && new AsnReader(type, AsnEncodingRules.BER).ReadObjectIdentifier() == DataOid
                && Values(signer, MessageDigestOid).Count == 1
                && Values(signer, SigningTimeOid).Count <= 1
                && Values(signer, SigningCertificateOid) is [var named]
                && Names(named, certificate, Oids.Sha256, out left);
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether the signed attributes of a time-stamp token name the certificate that signed it (RFC 3161 §2.4.1, RFC 5816): by the
    /// first signing-certificate attribute (SHA-1), by the second one (SHA-2), or by both alike. The digest only ties the
    /// token to one certificate of the same key; the token's own digests are SHA-2 (<see cref="TimeStampTokens.Verify"/>).
    /// </summary>
    /// <param name="signer">The signer of the token.</param>
    /// <param name="certificate">Its certificate.</param>
    /// <returns>Whether they do.</returns>
    public static bool NameAuthority(SignerInfo signer, X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(certificate);
        var first = Values(signer, FirstSigningCertificateOid);
        var second = Values(signer, SigningCertificateOid);
        try
        {
            return first.Count <= 1 && second.Count <= 1 && first.Count + second.Count > 0
                && first.TrueForAll(v => Names(v, certificate, Sha1Oid, out var left) && left is null)
                && second.TrueForAll(v => Names(v, certificate, Oids.Sha256, out var left) && left is null);
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    /// <summary>
    /// The values of a signed attribute, of every attribute of that name together.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="oid">The attribute.</param>
    /// <returns>The encodings.</returns>
    private static List<byte[]> Values(SignerInfo signer, string oid)
        => [.. signer.SignedAttributes.Cast<CryptographicAttributeObject>().Where(a => a.Oid.Value == oid).SelectMany(static a => a.Values.Cast<AsnEncodedData>()).Select(static v => v.RawData)];

    /// <summary>
    /// Whether a signing-certificate attribute names a certificate: its first entry is the signer's (RFC 5035 §4). A digest of the
    /// national algorithms is handed back for the provider's library.
    /// </summary>
    /// <param name="attribute">The attribute's value.</param>
    /// <param name="certificate">The certificate.</param>
    /// <param name="unnamed">The digest of an entry that names none: SHA-256, or SHA-1 in the first attribute.</param>
    /// <param name="left">The digest nobody compared yet, or <see langword="null"/>.</param>
    /// <returns>Whether it does, as far as the server can tell.</returns>
    /// <exception cref="AsnContentException">It is no such attribute.</exception>
    private static bool Names(byte[] attribute, X509Certificate2 certificate, string unnamed, out CertificateDigest? left)
    {
        left = null;
        var first = new AsnReader(attribute, AsnEncodingRules.BER).ReadSequence().ReadSequence().ReadSequence();
        var algorithm = first.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence) ? first.ReadSequence().ReadObjectIdentifier() : unnamed;
        var digest = first.ReadOctetString();

        // The issuer and the serial number, where the entry gives them, are the certificate's too.
        if (first.HasData)
        {
            var issuer = first.ReadSequence();
            issuer.ReadSequence();
            if (!issuer.ReadIntegerBytes().Span.SequenceEqual(certificate.SerialNumberBytes.Span))
            {
                return false;
            }
        }

        if (SignatureAlgorithms.IsNational(algorithm))
        {
            left = new CertificateDigest(algorithm, digest);
            return true;
        }

        return algorithm switch
        {
            Oids.Sha256 => CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), digest),
            Oids.Sha384 => CryptographicOperations.FixedTimeEquals(SHA384.HashData(certificate.RawData), digest),
            Oids.Sha512 => CryptographicOperations.FixedTimeEquals(SHA512.HashData(certificate.RawData), digest),
            Sha1Oid when unnamed == Sha1Oid => CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(), digest),
            _ => false,
        };
    }
}

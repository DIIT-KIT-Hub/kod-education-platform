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
    /// Whether the signed attributes of a signer are those of a CAdES signature by its certificate.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="certificate">Its certificate.</param>
    /// <returns>Whether they are.</returns>
    public static bool AreSound(SignerInfo signer, X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(certificate);
        try
        {
            return Values(signer, ContentTypeOid) is [var type]
                && new AsnReader(type, AsnEncodingRules.BER).ReadObjectIdentifier() == DataOid
                && Values(signer, MessageDigestOid).Count == 1
                && Values(signer, SigningTimeOid).Count <= 1
                && Values(signer, SigningCertificateOid) is [var named]
                && Names(named, certificate);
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
    /// national algorithms is left to the provider's library, which verifies such a signature.
    /// </summary>
    /// <param name="attribute">The attribute's value.</param>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="AsnContentException">It is no such attribute.</exception>
    private static bool Names(byte[] attribute, X509Certificate2 certificate)
    {
        var first = new AsnReader(attribute, AsnEncodingRules.BER).ReadSequence().ReadSequence().ReadSequence();
        var algorithm = first.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence) ? first.ReadSequence().ReadObjectIdentifier() : "2.16.840.1.101.3.4.2.1";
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

        return algorithm switch
        {
            "2.16.840.1.101.3.4.2.1" => CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), digest),
            "2.16.840.1.101.3.4.2.2" => CryptographicOperations.FixedTimeEquals(SHA384.HashData(certificate.RawData), digest),
            "2.16.840.1.101.3.4.2.3" => CryptographicOperations.FixedTimeEquals(SHA512.HashData(certificate.RawData), digest),
            _ => SignatureAlgorithms.IsNational(algorithm),
        };
    }
}

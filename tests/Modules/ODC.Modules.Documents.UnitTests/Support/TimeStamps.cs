using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// RFC 3161 time-stamps of a test authority's time-stamping service, as a provider's server signs them.
/// </summary>
internal static class TimeStamps
{
    /// <summary>
    /// A certificate of a time-stamping service of an authority (the extended key usage RFC 3161 asks for), in force a
    /// year around a moment.
    /// </summary>
    /// <param name="authority">The authority.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The certificate with its private key.</returns>
    public static X509Certificate2 Service(TestAuthority authority, DateTimeOffset now) => authority.Issue(
        new X500DistinguishedName("CN=Служба позначок часу"),
        now.AddYears(-1),
        now.AddYears(1),
        usage: X509KeyUsageFlags.DigitalSignature,
        qualified: false,
        extensions: [new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.8") }, critical: true)]);

    /// <summary>
    /// An RFC 3161 time-stamp token of bytes (SHA-256), signed by a time-stamping service.
    /// </summary>
    /// <param name="data">The bytes it covers.</param>
    /// <param name="service">The certificate of the service with its key.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <returns>The token.</returns>
    public static byte[] Token(byte[] data, X509Certificate2 service, DateTimeOffset at)
    {
        var info = new Rfc3161TimestampTokenInfo(new Oid("1.2.3.4"), new Oid("2.16.840.1.101.3.4.2.1"), SHA256.HashData(data), new byte[] { 1, 2, 3 }, at);
        var token = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()));
        var stamper = new CmsSigner(service) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
        stamper.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", SigningCertificate(service)));
        token.ComputeSignature(stamper);
        return token.Encode();
    }

    /// <summary>
    /// The ESS signing-certificate-v2 attribute naming a certificate by its SHA-256 (RFC 5035).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The attribute's value.</returns>
    private static byte[] SigningCertificate(X509Certificate2 certificate)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    writer.WriteOctetString(SHA256.HashData(certificate.RawData));
                }
            }
        }

        return writer.Encode();
    }
}

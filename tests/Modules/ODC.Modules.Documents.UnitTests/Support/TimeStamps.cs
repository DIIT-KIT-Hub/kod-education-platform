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
    /// The extended key usage of time-stamping (<c>id-kp-timeStamping</c>).
    /// </summary>
    public const string TimeStamping = "1.3.6.1.5.5.7.3.8";

    /// <summary>
    /// Another extended key usage: signing OCSP answers.
    /// </summary>
    public const string OcspSigning = "1.3.6.1.5.5.7.3.9";

    /// <summary>
    /// A certificate of a time-stamping service of an authority (the extended key usage RFC 3161 asks for), in force a
    /// year around a moment.
    /// </summary>
    /// <param name="authority">The authority.</param>
    /// <param name="now">The moment.</param>
    /// <param name="critical">Whether the extended key usage is critical.</param>
    /// <param name="usages">The extended key usages (time-stamping alone by default).</param>
    /// <returns>The certificate with its private key.</returns>
    public static X509Certificate2 Service(TestAuthority authority, DateTimeOffset now, bool critical = true, params string[] usages) => authority.Issue(
        new X500DistinguishedName("CN=Служба позначок часу"),
        now.AddYears(-1),
        now.AddYears(1),
        usage: X509KeyUsageFlags.DigitalSignature,
        qualified: false,
        extensions: [new X509EnhancedKeyUsageExtension(Usages(usages.Length == 0 ? [TimeStamping] : usages), critical)]);

    /// <summary>
    /// An RFC 3161 time-stamp token of bytes (SHA-256), signed by a time-stamping service.
    /// </summary>
    /// <param name="data">The bytes it covers.</param>
    /// <param name="service">The certificate of the service with its key.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <param name="naming">The signed attribute that names the service's certificate (signing-certificate-v2 by default).</param>
    /// <returns>The token.</returns>
    public static byte[] Token(byte[] data, X509Certificate2 service, DateTimeOffset at, AsnEncodedData? naming = null)
        => Stamp(SHA256.HashData(data), "2.16.840.1.101.3.4.2.1", [1, 2, 3], service, at, naming);

    /// <summary>
    /// An RFC 3161 time-stamp token of a digest, signed by a time-stamping service.
    /// </summary>
    /// <param name="imprint">The digest it covers.</param>
    /// <param name="algorithm">The identifier of the digest's algorithm.</param>
    /// <param name="nonce">The nonce of the request.</param>
    /// <param name="service">The certificate of the service with its key.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <param name="naming">The signed attribute that names the service's certificate (signing-certificate-v2 by default).</param>
    /// <returns>The token.</returns>
    public static byte[] Stamp(byte[] imprint, string algorithm, byte[] nonce, X509Certificate2 service, DateTimeOffset at, AsnEncodedData? naming = null)
    {
        var info = new Rfc3161TimestampTokenInfo(new Oid("1.2.3.4"), new Oid(algorithm), imprint, serialNumber: new byte[] { 1, 2, 3 }, at, nonce: nonce);
        var token = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()));
        var stamper = new CmsSigner(service) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
        stamper.SignedAttributes.Add(naming ?? new AsnEncodedData("1.2.840.113549.1.9.16.2.47", SigningCertificate(service)));
        token.ComputeSignature(stamper);
        return token.Encode();
    }

    /// <summary>
    /// A token as a service answers a request that does not ask for its certificate (RFC 3161 §2.4.1, review R3-D02): the
    /// same token without any certificate.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The token without certificates.</returns>
    public static byte[] WithoutCertificates(byte[] token)
    {
        var cms = new SignedCms();
        cms.Decode(token);
        foreach (var certificate in cms.Certificates.Cast<X509Certificate2>().ToList())
        {
            cms.RemoveCertificate(certificate);
        }

        return cms.Encode();
    }

    /// <summary>
    /// The ESS signing-certificate-v2 attribute naming a certificate by its SHA-256 (RFC 5035).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The attribute's value.</returns>
    public static byte[] SigningCertificate(X509Certificate2 certificate) => SigningCertificate(SHA256.HashData(certificate.RawData));

    /// <summary>
    /// A signing-certificate attribute naming a certificate by a digest.
    /// </summary>
    /// <param name="digest">The digest.</param>
    /// <param name="algorithm">The digest's algorithm, or <see langword="null"/> to leave it out (the attribute's own).</param>
    /// <returns>The attribute's value.</returns>
    public static byte[] SigningCertificate(byte[] digest, string? algorithm = null)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    if (algorithm is not null)
                    {
                        using (writer.PushSequence())
                        {
                            writer.WriteObjectIdentifier(algorithm);
                        }
                    }

                    writer.WriteOctetString(digest);
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// A collection of extended key usages.
    /// </summary>
    /// <param name="usages">The usages.</param>
    /// <returns>The collection.</returns>
    private static OidCollection Usages(string[] usages)
    {
        var collection = new OidCollection();
        foreach (var usage in usages)
        {
            collection.Add(new Oid(usage));
        }

        return collection;
    }
}

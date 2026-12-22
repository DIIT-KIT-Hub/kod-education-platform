using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// The certification authority of the test host: a self-signed root the application trusts
/// (<c>Signing:AdditionalTrustAnchors</c>) that issues qualified signing certificates of people as the Ukrainian
/// providers name them.
/// </summary>
public sealed class TestAuthority : IDisposable
{
    /// <summary>
    /// The qualified-certificate statements extension with the EU compliance statement (QcCompliance).
    /// </summary>
    private static readonly byte[] QcStatements = [0x30, 0x0A, 0x30, 0x08, 0x06, 0x06, 0x04, 0x00, 0x8E, 0x46, 0x01, 0x01];

    /// <summary>
    /// The key of the root.
    /// </summary>
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>
    /// Initializes a new instance of the <see cref="TestAuthority"/> class.
    /// </summary>
    /// <param name="name">The name of the authority.</param>
    public TestAuthority(string name = "Тестовий ЦСК")
    {
        var request = new CertificateRequest($"CN={name}, O=Тести", _key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        Root = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddYears(-20), DateTimeOffset.UtcNow.AddYears(20));
    }

    /// <summary>
    /// Gets the root certificate.
    /// </summary>
    public X509Certificate2 Root { get; }

    /// <summary>
    /// The name of a person as the providers write it: surname, given names, the tax number and the organization.
    /// </summary>
    /// <param name="surname">The surname.</param>
    /// <param name="givenNames">The given names.</param>
    /// <param name="taxNumber">The taxpayer number (РНОКПП) of the person: the server accepts a signature only when it is
    /// the number of the signer's account (the demo accounts' numbers are in <c>DatabaseInitializer.DemoStaff</c>).</param>
    /// <returns>The name.</returns>
    public static X500DistinguishedName Person(string surname, string givenNames, string taxNumber)
    {
        var name = new X500DistinguishedNameBuilder();
        name.AddOrganizationName("Моя організація");
        name.Add("2.5.4.4", surname, UniversalTagNumber.UTF8String);
        name.Add("2.5.4.42", givenNames, UniversalTagNumber.UTF8String);
        name.AddCommonName($"{surname} {givenNames}");
        name.Add("2.5.4.5", $"TINUA-{taxNumber}", UniversalTagNumber.PrintableString);
        return name.Build();
    }

    /// <summary>
    /// Makes a detached CAdES signature of bytes with a signing time.
    /// </summary>
    /// <param name="certificate">The certificate with its key.</param>
    /// <param name="data">The signed bytes.</param>
    /// <param name="at">The signing time.</param>
    /// <returns>The signature.</returns>
    public static byte[] Sign(X509Certificate2 certificate, byte[] data, DateTimeOffset at)
    {
        var cms = new SignedCms(new ContentInfo(data), detached: true);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", SigningCertificate(certificate)));
        signer.SignedAttributes.Add(new Pkcs9SigningTime(at.UtcDateTime));
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    /// <summary>
    /// Makes an enveloped CAdES signature (the signed bytes inside) with a signing time: the answer to the cabinet's
    /// challenge of a taxpayer number.
    /// </summary>
    /// <param name="certificate">The certificate with its key.</param>
    /// <param name="data">The signed bytes.</param>
    /// <param name="at">The signing time.</param>
    /// <returns>The signature.</returns>
    public static byte[] SignEnveloped(X509Certificate2 certificate, byte[] data, DateTimeOffset at)
    {
        var cms = new SignedCms(new ContentInfo(data), detached: false);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", SigningCertificate(certificate)));
        signer.SignedAttributes.Add(new Pkcs9SigningTime(at.UtcDateTime));
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    /// <summary>
    /// A certificate signed by nobody but its own key, with every extension a qualified one has (the forged one).
    /// </summary>
    /// <param name="subject">The owner.</param>
    /// <param name="from">The start of the validity.</param>
    /// <param name="to">The end of the validity.</param>
    /// <returns>The certificate with its private key.</returns>
    public static X509Certificate2 SelfSigned(X500DistinguishedName subject, DateTimeOffset from, DateTimeOffset to)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        request.CertificateExtensions.Add(new X509Extension("1.3.6.1.5.5.7.1.3", QcStatements, false));
        return request.CreateSelfSigned(from, to);
    }

    /// <summary>
    /// Issues a certificate of a person.
    /// </summary>
    /// <param name="subject">The owner.</param>
    /// <param name="from">The start of the validity.</param>
    /// <param name="to">The end of the validity.</param>
    /// <param name="rsa">Whether the key is RSA (otherwise ECDSA P-256).</param>
    /// <param name="usage">The key usage, or <see langword="null"/> for none.</param>
    /// <param name="qualified">Whether it carries the qualified-certificate statements.</param>
    /// <returns>The certificate with its private key.</returns>
    public X509Certificate2 Issue(
        X500DistinguishedName subject,
        DateTimeOffset from,
        DateTimeOffset to,
        bool rsa = false,
        X509KeyUsageFlags? usage = X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation,
        bool qualified = true)
    {
        using AsymmetricAlgorithm key = rsa ? RSA.Create(2048) : ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = key is RSA rsaKey
            ? new CertificateRequest(subject, rsaKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            : new CertificateRequest(subject, (ECDsa)key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        if (usage is { } flags)
        {
            request.CertificateExtensions.Add(new X509KeyUsageExtension(flags, true));
        }

        if (qualified)
        {
            request.CertificateExtensions.Add(new X509Extension("1.3.6.1.5.5.7.1.3", QcStatements, false));
        }

        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(Root, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        var serial = RandomNumberGenerator.GetBytes(12);
        serial[0] &= 0x7f;
        using var issued = request.Create(Root.SubjectName, X509SignatureGenerator.CreateForECDsa(_key), from, to, serial);
        return key is RSA r ? issued.CopyWithPrivateKey(r) : issued.CopyWithPrivateKey((ECDsa)key);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Root.Dispose();
        _key.Dispose();
    }

    /// <summary>
    /// The signing-certificate attribute (ESS, version 2): the SHA-256 of the signer's certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The attribute's value (DER).</returns>
    private static byte[] SigningCertificate(X509Certificate2 certificate)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence())
        using (writer.PushSequence())
        {
            writer.WriteOctetString(SHA256.HashData(certificate.RawData));
        }

        return writer.Encode();
    }
}

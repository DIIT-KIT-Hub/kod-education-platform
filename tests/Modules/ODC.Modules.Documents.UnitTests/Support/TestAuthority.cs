using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// A certification authority of the tests: a self-signed root that issues qualified signing certificates of people as
/// the Ukrainian providers name them, and the trust that knows only this root.
/// </summary>
internal sealed class TestAuthority : IDisposable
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
        : this(name, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TestAuthority"/> class whose certificate names another authority's
    /// key.
    /// </summary>
    /// <param name="name">The name of the authority.</param>
    /// <param name="keyIdentifier">The subject key identifier to write, or <see langword="null"/> for the key's own.</param>
    private TestAuthority(string name, X509SubjectKeyIdentifierExtension? keyIdentifier)
    {
        var request = new CertificateRequest($"CN={name}, O=Тести", _key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(keyIdentifier ?? new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        Root = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddYears(-20), DateTimeOffset.UtcNow.AddYears(20));
    }

    /// <summary>
    /// Gets the root certificate.
    /// </summary>
    public X509Certificate2 Root { get; }

    /// <summary>
    /// Gets a trust that knows only this root (no revocation check).
    /// </summary>
    public ICertificateTrust Trust => TrustListing();

    /// <summary>
    /// The name of a person as the providers write it: surname, given names, the tax number and the organization.
    /// </summary>
    /// <param name="surname">The surname.</param>
    /// <param name="givenNames">The given names.</param>
    /// <param name="taxNumber">The taxpayer number written as «TINUA-…», or <see langword="null"/> for none.</param>
    /// <returns>The name.</returns>
    public static X500DistinguishedName Person(string surname, string givenNames, string? taxNumber = "1234567899")
    {
        var name = new X500DistinguishedNameBuilder();
        name.AddOrganizationName("Тестова організація");
        name.Add("2.5.4.4", surname, UniversalTagNumber.UTF8String);
        name.Add("2.5.4.42", givenNames, UniversalTagNumber.UTF8String);
        name.AddCommonName($"{surname} {givenNames}");
        if (taxNumber is not null)
        {
            name.Add("2.5.4.5", $"TINUA-{taxNumber}", UniversalTagNumber.PrintableString);
        }

        return name.Build();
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
    /// <param name="weakKey">A key to certify instead of a new one (a weak one).</param>
    /// <param name="extensions">Further extensions (the extended key usage of a time-stamping authority).</param>
    /// <returns>The certificate with its private key.</returns>
    public X509Certificate2 Issue(
        X500DistinguishedName subject,
        DateTimeOffset from,
        DateTimeOffset to,
        bool rsa = false,
        X509KeyUsageFlags? usage = X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation,
        bool qualified = true,
        AsymmetricAlgorithm? weakKey = null,
        params X509Extension[] extensions)
    {
        using AsymmetricAlgorithm key = weakKey ?? (rsa ? RSA.Create(2048) : ECDsa.Create(ECCurve.NamedCurves.nistP256));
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

        foreach (var extension in extensions)
        {
            request.CertificateExtensions.Add(extension);
        }

        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(Root, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        var serial = RandomNumberGenerator.GetBytes(12);
        serial[0] &= 0x7f;
        using var issued = request.Create(Root.SubjectName, X509SignatureGenerator.CreateForECDsa(_key), from, to, serial);
        return key is RSA r ? issued.CopyWithPrivateKey(r) : issued.CopyWithPrivateKey((ECDsa)key);
    }

    /// <summary>
    /// The trust that knows this root and lists further certificates by themselves (time-stamping services).
    /// </summary>
    /// <param name="listed">The certificates.</param>
    /// <returns>The trust.</returns>
    public ICertificateTrust TrustListing(params X509Certificate2[] listed) => new RootTrust(Root, listed);

    /// <summary>
    /// An authority with a key of its own that takes this one's name and key identifier: what tells them apart is only
    /// the certificate itself (audit SIG-04).
    /// </summary>
    /// <returns>The impostor.</returns>
    public TestAuthority Impostor() => new("Тестовий ЦСК", Root.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Single());

    /// <summary>
    /// Signs bytes with the authority's key, as it signs OCSP answers and revocation lists.
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The ECDSA signature with SHA-256 (DER).</returns>
    public byte[] Sign(byte[] data) => _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    /// <inheritdoc />
    public void Dispose()
    {
        Root.Dispose();
        _key.Dispose();
    }

    /// <summary>
    /// The trust of one root.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="listed">The other certificates listed.</param>
    private sealed class RootTrust(X509Certificate2 root, X509Certificate2[] listed) : ICertificateTrust
    {
        /// <inheritdoc />
        public Task<CertificateTrustResult> CheckAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken)
            => Task.FromResult(CertificateChains.Check(certificate, extra, [root], at).Result);

        /// <inheritdoc />
        public bool MayBeCarried(X509Certificate2 certificate) => new ListedCertificates([root]).MayBeCarried(certificate);

        /// <inheritdoc />
        public bool IsListed(X509Certificate2 certificate) => new ListedCertificates([root, .. listed]).Contains(certificate);

        /// <inheritdoc />
        public X509Certificate2Collection AllListed() => [root, .. listed];
    }
}

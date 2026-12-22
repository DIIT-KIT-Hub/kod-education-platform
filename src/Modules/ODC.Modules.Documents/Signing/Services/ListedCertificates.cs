using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The certificates of a trust list as the measure of those a signature carries (audit SIG-04): a certification
/// authority comes from the trust list, never from a signature. A signature may bring an authority's certificate only
/// when it is, byte for byte, one of the list; so nobody makes an authority of their own with a listed one's name and
/// key identifier and has a verifier build the chain through it.
/// </summary>
internal sealed class ListedCertificates
{
    /// <summary>
    /// The certificates of each trust list snapshot (read once per snapshot).
    /// </summary>
    private static readonly ConditionalWeakTable<TrustList, ListedCertificates> Snapshots = [];

    /// <summary>
    /// The SHA-256 digests of the certificates.
    /// </summary>
    private readonly HashSet<string> _digests = new(StringComparer.Ordinal);

    /// <summary>
    /// The names of the certification authorities among them, as text without regard to case or string type.
    /// </summary>
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The key identifiers of the certification authorities among them.
    /// </summary>
    private readonly HashSet<string> _keys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes a new instance of the <see cref="ListedCertificates"/> class.
    /// </summary>
    /// <param name="certificates">The certificates of the list.</param>
    public ListedCertificates(X509Certificate2Collection certificates)
    {
        ArgumentNullException.ThrowIfNull(certificates);
        All = certificates;
        foreach (var certificate in certificates)
        {
            _digests.Add(DigestOf(certificate));
            if (!IsAuthority(certificate))
            {
                continue;
            }

            Authorities.Add(certificate);
            _names.Add(certificate.SubjectName.Name);
            if (KeyOf(certificate) is { } key)
            {
                _keys.Add(key);
            }
        }
    }

    /// <summary>
    /// Gets every certificate of the list (the time-stamping authorities' and OCSP responders' among them).
    /// </summary>
    public X509Certificate2Collection All { get; }

    /// <summary>
    /// Gets the certification authorities of the list.
    /// </summary>
    public X509Certificate2Collection Authorities { get; } = [];

    /// <summary>
    /// The certificates of a trust list.
    /// </summary>
    /// <param name="list">The trust list.</param>
    /// <returns>The certificates.</returns>
    public static ListedCertificates Of(TrustList list) => Snapshots.GetValue(list, static l =>
    {
        var cms = new SignedCms();
        cms.Decode(l.Certificates);
        return new ListedCertificates(cms.Certificates);
    });

    /// <summary>
    /// Tells whether a certificate is that of a certification authority: basic constraints with the CA flag, and the
    /// right to sign certificates where key usage is given (an end-entity certificate slipped into the bundle would
    /// otherwise be trusted as a chain of its own).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns><see langword="true"/> for a CA certificate.</returns>
    public static bool IsAuthority(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var usage = UsageOf(certificate);
        return ClaimsAuthority(certificate) && (usage is null || usage.KeyUsages.HasFlag(X509KeyUsageFlags.KeyCertSign));
    }

    /// <summary>
    /// Tells whether a certificate claims to be an authority's in any way: the CA flag of the basic constraints or the
    /// right to sign certificates.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    public static bool MayIssue(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return ClaimsAuthority(certificate) || UsageOf(certificate)?.KeyUsages.HasFlag(X509KeyUsageFlags.KeyCertSign) == true;
    }

    /// <summary>
    /// Whether the list holds this very certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    public bool Contains(X509Certificate2 certificate) => _digests.Contains(DigestOf(certificate));

    /// <summary>
    /// Whether a signature may carry a certificate: one of the list itself, else one that is no authority's and takes
    /// neither the name nor the key identifier of a listed authority.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it may.</returns>
    public bool MayBeCarried(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return Contains(certificate)
            || (!MayIssue(certificate)
                && !_names.Contains(certificate.SubjectName.Name)
                && (KeyOf(certificate) is not { } key || !_keys.Contains(key)));
    }

    /// <summary>
    /// The certificates of the list that issued a certificate: named as its issuer, with the key identifier it gives and,
    /// where the server knows the algorithm (SHA-2 with RSA or ECDSA), whose key really signed it. An issuer whose key is
    /// of the national algorithms is told by its name and key identifier; the signature is then verified by the
    /// provider's library, which has the authorities of the list and no other.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The issuers.</returns>
    public IEnumerable<X509Certificate2> IssuersOf(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var name = certificate.IssuerName.RawData;
        var key = certificate.Extensions.OfType<X509AuthorityKeyIdentifierExtension>().FirstOrDefault()?.KeyIdentifier;
        return Authorities.Where(a => a.SubjectName.RawData.AsSpan().SequenceEqual(name)
            && (key is not { } named || a.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Any(k => k.SubjectKeyIdentifierBytes.Span.SequenceEqual(named.Span)))
            && SignedEncoding.Read(certificate.RawData)?.VerifiedBy(a) != false);
    }

    /// <summary>
    /// Whether the basic constraints of a certificate have the CA flag.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether they do.</returns>
    private static bool ClaimsAuthority(X509Certificate2 certificate)
        => certificate.Extensions.OfType<X509BasicConstraintsExtension>().Any(static c => c.CertificateAuthority);

    /// <summary>
    /// The key usage of a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The extension, or <see langword="null"/>.</returns>
    private static X509KeyUsageExtension? UsageOf(X509Certificate2 certificate) => certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault();

    /// <summary>
    /// The key identifier of a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The identifier (hexadecimal), or <see langword="null"/>.</returns>
    private static string? KeyOf(X509Certificate2 certificate) => certificate.Extensions.OfType<X509SubjectKeyIdentifierExtension>().FirstOrDefault()?.SubjectKeyIdentifier;

    /// <summary>
    /// The SHA-256 digest of a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The digest (hexadecimal).</returns>
    private static string DigestOf(X509Certificate2 certificate) => Convert.ToHexString(SHA256.HashData(certificate.RawDataMemory.Span));
}

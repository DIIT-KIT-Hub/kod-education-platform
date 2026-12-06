using System.Runtime.CompilerServices;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The CA certificates of the current trust list (<c>CACertificates.p7b</c> of the central certification authority)
/// as the anchors of signers' certificates, plus the anchors a deployment names itself
/// (<see cref="SigningOptions.AdditionalTrustAnchors"/>: its own test CA); revocation is asked of the CAs when
/// <see cref="SigningOptions.CheckRevocation"/> is on.
/// </summary>
/// <param name="store">The trust list.</param>
/// <param name="options">The signing options.</param>
/// <param name="environment">The host environment (relative paths of the additional anchors).</param>
internal sealed class QualifiedCertificateTrust(TrustListStore store, IOptions<SigningOptions> options, IWebHostEnvironment environment) : ICertificateTrust
{
    /// <summary>
    /// The anchors of each trust list snapshot (read once per snapshot).
    /// </summary>
    private readonly ConditionalWeakTable<TrustList, X509Certificate2Collection> _anchors = [];

    /// <summary>
    /// The additional anchors (read once).
    /// </summary>
    private readonly Lazy<X509Certificate2Collection> _additional = new(() => Additional(options.Value.AdditionalTrustAnchors, environment.ContentRootPath));

    /// <inheritdoc />
    public CertificateTrustResult Check(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at)
    {
        var authorities = new X509Certificate2Collection();
        authorities.AddRange(_anchors.GetValue(store.Current, static list => Authorities(list.Certificates)));
        authorities.AddRange(_additional.Value);
        return CertificateChains.Check(certificate, extra, authorities, at, options.Value.CheckRevocation);
    }

    /// <summary>
    /// Reads the CA certificates of a trust list's bundle. Only certificates of certification authorities become
    /// anchors (basic constraints with the CA flag, and the right to sign certificates where key usage is given): an
    /// end-entity certificate slipped into the bundle would otherwise be trusted as a chain of its own.
    /// </summary>
    /// <param name="bundle">The PKCS#7 bundle.</param>
    /// <returns>The certificates.</returns>
    private static X509Certificate2Collection Authorities(byte[] bundle)
    {
        var cms = new SignedCms();
        cms.Decode(bundle);
        var result = new X509Certificate2Collection();
        foreach (var certificate in cms.Certificates)
        {
            if (IsAuthority(certificate))
            {
                result.Add(certificate);
            }
        }

        return result;
    }

    /// <summary>
    /// Tells whether a certificate is that of a certification authority.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns><see langword="true"/> for a CA certificate.</returns>
    private static bool IsAuthority(X509Certificate2 certificate)
    {
        var constraints = certificate.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault();
        var usage = certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault();
        return constraints is { CertificateAuthority: true }
            && (usage is null || usage.KeyUsages.HasFlag(X509KeyUsageFlags.KeyCertSign));
    }

    /// <summary>
    /// Reads the additional anchors (PEM or DER files).
    /// </summary>
    /// <param name="paths">The files.</param>
    /// <param name="root">The folder relative paths start from.</param>
    /// <returns>The certificates.</returns>
    private static X509Certificate2Collection Additional(IEnumerable<string> paths, string root)
    {
        var result = new X509Certificate2Collection();
        foreach (var path in paths.Where(static p => !string.IsNullOrWhiteSpace(p)))
        {
            result.Add(X509CertificateLoader.LoadCertificateFromFile(Path.GetFullPath(path, root)));
        }

        return result;
    }
}

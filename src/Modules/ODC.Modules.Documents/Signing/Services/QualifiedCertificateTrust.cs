using System.Runtime.CompilerServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The CA certificates of the current trust list (<c>CACertificates.p7b</c> of the central certification authority)
/// as the anchors of signers' certificates, plus the anchors a deployment names itself
/// (<see cref="SigningOptions.AdditionalTrustAnchors"/>: its own test CA); the CAs are asked whether the certificates of
/// the chain are in force (<see cref="CertificateStatus"/>) when <see cref="SigningOptions.CheckRevocation"/> is on.
/// </summary>
/// <param name="store">The trust list.</param>
/// <param name="options">The signing options.</param>
/// <param name="status">Asks the CAs.</param>
/// <param name="environment">The host environment (relative paths of the additional anchors).</param>
internal sealed class QualifiedCertificateTrust(TrustListStore store, IOptions<SigningOptions> options, CertificateStatus status, IWebHostEnvironment environment) : ICertificateTrust, IValidationDataSource
{
    /// <summary>
    /// The certificates of each trust list snapshot with the additional anchors (read once per snapshot).
    /// </summary>
    private readonly ConditionalWeakTable<TrustList, ListedCertificates> _listed = [];

    /// <summary>
    /// The additional anchors (read once).
    /// </summary>
    private readonly Lazy<X509Certificate2Collection> _additional = new(() => Additional(options.Value.AdditionalTrustAnchors, environment.ContentRootPath));

    /// <inheritdoc />
    public Task<CertificateTrustResult> CheckAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken)
        => CheckAsync(certificate, extra, at, null, cancellationToken);

    /// <inheritdoc />
    public async Task<(CertificateTrustResult Result, CertificateEvidence Evidence)> GatherAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var evidence = new CertificateEvidence();
        var result = await CheckAsync(certificate, extra, at, evidence, cancellationToken);
        return (result, result == CertificateTrustResult.Trusted ? evidence : new CertificateEvidence());
    }

    /// <inheritdoc />
    public CertificateEvidence ChainOf(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at)
    {
        var evidence = new CertificateEvidence();
        foreach (var link in CertificateChains.Check(certificate, extra, Listed().Authorities, at).Chain)
        {
            evidence.Add(link);
        }

        return evidence;
    }

    /// <inheritdoc />
    public bool MayBeCarried(X509Certificate2 certificate) => Listed().MayBeCarried(certificate);

    /// <inheritdoc />
    public bool IsListed(X509Certificate2 certificate) => Listed().Contains(certificate);

    /// <inheritdoc />
    public X509Certificate2Collection AllListed() => Listed().All;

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

    /// <summary>
    /// Checks a certificate, and keeps its chain and the answers about it when asked to.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="extra">Other certificates to build the chain with.</param>
    /// <param name="at">The moment the chain must have been valid.</param>
    /// <param name="evidence">Takes the validation data, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<CertificateTrustResult> CheckAsync(
        X509Certificate2 certificate,
        X509Certificate2Collection extra,
        DateTimeOffset at,
        CertificateEvidence? evidence,
        CancellationToken cancellationToken)
    {
        var listed = Listed();

        // The chain is built offline first: only a certificate that chains to the trust list sends the server to the
        // addresses written in it, so a certificate anyone made never makes the server fetch where it says (R3-N04).
        var (result, chain) = CertificateChains.Check(certificate, extra, listed.Authorities, at);
        if (result != CertificateTrustResult.Trusted)
        {
            return result;
        }

        // Every certificate but the root, which the trust list itself vouches for, is signed with an algorithm and a key the
        // server accepts (audit SIG-08: the system's chain still takes SHA-1 on some platforms).
        for (var i = 0; i + 1 < chain.Count; i++)
        {
            if (SignedEncoding.Read(chain[i].RawData)?.VerifiedBy(chain[i + 1]) != true)
            {
                return CertificateTrustResult.Untrusted;
            }
        }

        if (evidence is not null)
        {
            foreach (var link in chain)
            {
                evidence.Add(link);
            }
        }

        return options.Value.CheckRevocation ? await status.CheckAsync(chain, listed, evidence, cancellationToken) : result;
    }

    /// <summary>
    /// The certificates of the current trust list with the additional anchors.
    /// </summary>
    /// <returns>The certificates.</returns>
    private ListedCertificates Listed() => _listed.GetValue(store.Current, list =>
    {
        if (_additional.Value.Count == 0)
        {
            return ListedCertificates.Of(list);
        }

        var all = new X509Certificate2Collection();
        all.AddRange(ListedCertificates.Of(list).All);
        all.AddRange(_additional.Value);
        return new ListedCertificates(all);
    });
}

using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Processing.Core.Security;

/// <summary>
/// The one authority whose certificates the cabinet and the processing service accept from each other. The authorities the
/// system trusts count for nothing, nothing is downloaded and no revocation is asked for: neither side of this connection
/// has a way out to a network. A certificate that must stop working is replaced together with the authority, or its name
/// leaves the list of the allowed ones.
/// </summary>
public sealed class PinnedAuthority : IDisposable
{
    /// <summary>
    /// The usage of a server's certificate.
    /// </summary>
    public const string ServerUsage = "1.3.6.1.5.5.7.3.1";

    /// <summary>
    /// The usage of a client's certificate.
    /// </summary>
    public const string ClientUsage = "1.3.6.1.5.5.7.3.2";

    /// <summary>
    /// The certificates of the authority.
    /// </summary>
    private readonly X509Certificate2Collection _roots;

    /// <summary>
    /// Initializes a new instance of the <see cref="PinnedAuthority"/> class.
    /// </summary>
    /// <param name="roots">The certificates of the authority (disposed of with it).</param>
    /// <exception cref="CryptographicException">There is none, or one of them is no authority's.</exception>
    public PinnedAuthority(X509Certificate2Collection roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        if (roots.Count == 0 || !roots.All(static root => root.Extensions.OfType<X509BasicConstraintsExtension>().Any(static e => e.CertificateAuthority)))
        {
            throw new CryptographicException("The file names no certificate authority.");
        }

        _roots = roots;
    }

    /// <summary>
    /// Reads the authority from a PEM file.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The authority.</returns>
    public static PinnedAuthority Load(string path)
    {
        var roots = new X509Certificate2Collection();
        roots.ImportFromPemFile(path);
        return new PinnedAuthority(roots);
    }

    /// <summary>
    /// The rules a chain is built by: this authority alone, no download, no revocation, one usage.
    /// </summary>
    /// <param name="usage">The usage the certificate must allow.</param>
    /// <returns>A new policy.</returns>
    public X509ChainPolicy PolicyFor(string usage)
    {
        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            RevocationMode = X509RevocationMode.NoCheck,
            DisableCertificateDownloads = true,
        };
        policy.CustomTrustStore.AddRange(_roots);
        _ = policy.ApplicationPolicy.Add(new Oid(usage));
        return policy;
    }

    /// <summary>
    /// Whether this authority issued a certificate that is in force and allows a usage.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="usage">The usage.</param>
    /// <returns>Whether it did.</returns>
    public bool HasIssued(X509Certificate2 certificate, string usage)
    {
        using var chain = new X509Chain { ChainPolicy = PolicyFor(usage) };
        return chain.Build(certificate);
    }

    /// <summary>
    /// The check of a server's certificate by this authority alone: the name must match, and the chain must end in this
    /// authority. What the system's store holds decides nothing, so an authority added to it (or missing from it)
    /// changes no answer.
    /// </summary>
    /// <returns>The check.</returns>
    public RemoteCertificateValidationCallback ServerCheck()
        => (_, certificate, _, errors) =>
        {
            if (certificate is null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None)
            {
                return false;
            }

            using var presented = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            return HasIssued(presented, ServerUsage);
        };

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var root in _roots)
        {
            root.Dispose();
        }
    }
}

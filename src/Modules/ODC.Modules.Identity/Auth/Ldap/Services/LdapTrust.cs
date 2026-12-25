using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Options;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// Which certificate of a directory is trusted: one issued to the very host by an authority of
/// <see cref="LdapOptions.TrustedCertificates"/>, or of the system when the operator names none. There is no setting that
/// accepts any other. Whether it was revoked is not asked: an organization's own authority publishes that in the directory
/// itself more often than not.
/// </summary>
/// <param name="options">The settings.</param>
internal sealed class LdapTrust(IOptions<LdapOptions> options)
{
    /// <summary>
    /// The authorities the operator named, read once (a new file needs a restart).
    /// </summary>
    private readonly Lazy<X509Certificate2Collection> _authorities = new(() => Load(options.Value.TrustedCertificates));

    /// <summary>
    /// The rules of a TLS connection to a directory.
    /// </summary>
    /// <param name="host">The DNS name the certificate must be issued to.</param>
    /// <returns>The rules, for one connection.</returns>
    public SslClientAuthenticationOptions For(string host)
    {
        var policy = new X509ChainPolicy { RevocationMode = X509RevocationMode.NoCheck };

        // The certificate must be one of a TLS server.
        policy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
        if (_authorities.Value.Count > 0)
        {
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.CustomTrustStore.AddRange(_authorities.Value);
        }

        return new SslClientAuthenticationOptions
        {
            TargetHost = host,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CertificateChainPolicy = policy,
        };
    }

    /// <summary>
    /// Reads the authorities.
    /// </summary>
    /// <param name="files">The PEM files, checked at the start (<see cref="LdapSettings"/>).</param>
    /// <returns>The certificates.</returns>
    private static X509Certificate2Collection Load(List<string> files)
    {
        var certificates = new X509Certificate2Collection();
        files.ForEach(certificates.ImportFromPemFile);
        return certificates;
    }
}

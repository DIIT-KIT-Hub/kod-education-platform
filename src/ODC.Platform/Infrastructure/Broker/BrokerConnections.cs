using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RabbitMQ.Client;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// Makes the connections of the settings: over TLS the broker must prove its name with a certificate of the configured
/// authority, or of one the system trusts when none is configured.
/// </summary>
internal static class BrokerConnections
{
    /// <summary>
    /// The largest message the client takes, in bytes: every message of the cabinet is far smaller, and a larger one ends
    /// the connection instead of filling the memory.
    /// </summary>
    private const uint MaxMessageBytes = 1024 * 1024;

    /// <summary>
    /// The usage of a server's certificate (id-kp-serverAuth).
    /// </summary>
    private const string ServerUsage = "1.3.6.1.5.5.7.3.1";

    /// <summary>
    /// Makes the factory of a connection. The client's own recovery is off: <see cref="BrokerService"/> begins again from
    /// nothing after a loss, the first connection and the process's own queue included.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The factory.</returns>
    public static ConnectionFactory FactoryOf(BrokerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new ConnectionFactory
        {
            HostName = options.Host,
            Port = options.Port,
            VirtualHost = options.VirtualHost,
            UserName = options.UserName,
            Password = options.Password,
            Ssl = options.UseTls ? TlsOf(options) : new SslOption { Enabled = false },
            AutomaticRecoveryEnabled = false,
            TopologyRecoveryEnabled = false,
            RequestedHeartbeat = TimeSpan.FromSeconds(30),
            RequestedConnectionTimeout = TimeSpan.FromSeconds(10),
            HandshakeContinuationTimeout = TimeSpan.FromSeconds(10),
            ContinuationTimeout = TimeSpan.FromSeconds(20),
            MaxInboundMessageBodySize = MaxMessageBytes,
        };
    }

    /// <summary>
    /// Reads the certificates of an authority.
    /// </summary>
    /// <param name="path">The PEM file.</param>
    /// <returns>The certificates, at least one.</returns>
    /// <exception cref="CryptographicException">The file holds none.</exception>
    public static X509Certificate2Collection ReadAuthority(string path)
    {
        var authority = new X509Certificate2Collection();
        authority.ImportFromPemFile(path);
        return authority.Count > 0 ? authority : throw new CryptographicException("The file holds no certificate.");
    }

    /// <summary>
    /// Whether a server proved its name with a certificate of an authority.
    /// </summary>
    /// <param name="authority">The certificates of the authority.</param>
    /// <param name="certificate">The certificate of the server.</param>
    /// <param name="presented">The chain the server presented (its intermediate certificates).</param>
    /// <param name="errors">What the system found: only an unknown authority is forgiven here.</param>
    /// <returns>The result.</returns>
    internal static bool IsTrusted(X509Certificate2Collection authority, X509Certificate? certificate, X509Chain? presented, SslPolicyErrors errors)
    {
        if (certificate is null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None)
        {
            return false;
        }

        using var server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(ServerUsage));
        chain.ChainPolicy.CustomTrustStore.AddRange(authority);
        foreach (var element in presented?.ChainElements.AsEnumerable() ?? [])
        {
            chain.ChainPolicy.ExtraStore.Add(element.Certificate);
        }

        return chain.Build(server);
    }

    /// <summary>
    /// The TLS of the settings.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The options of the client.</returns>
    private static SslOption TlsOf(BrokerOptions options)
    {
        var tls = new SslOption { Enabled = true, ServerName = options.Host };
        if (!string.IsNullOrWhiteSpace(options.CertificateAuthorityPath))
        {
            // Read at every connection, so a renewed authority needs no restart.
            var authority = ReadAuthority(options.CertificateAuthorityPath);
            tls.CertificateValidationCallback = (_, certificate, chain, errors) => IsTrusted(authority, certificate, chain, errors);
        }

        return tls;
    }
}

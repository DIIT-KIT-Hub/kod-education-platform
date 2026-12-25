using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// The message broker between the processes of the cabinet (section <c>Broker</c>): RabbitMQ carries pointers to the
/// outbox and wake-up signals, never the data itself. Without a host nothing connects and every process works alone.
/// </summary>
public sealed class BrokerOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Broker";

    /// <summary>
    /// The configuration key of the host (read while the services are registered).
    /// </summary>
    public const string HostKey = "Broker:Host";

    /// <summary>
    /// Gets or sets the host name or address of the broker; empty means there is none.
    /// </summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets its port (5671 is AMQP over TLS, 5672 without it).
    /// </summary>
    [Range(1, 65_535)]
    public int Port { get; set; } = 5671;

    /// <summary>
    /// Gets or sets the virtual host that holds the cabinet's objects.
    /// </summary>
    [Required]
    [MaxLength(255)]
    public string VirtualHost { get; set; } = "odc";

    /// <summary>
    /// Gets or sets the account of this process.
    /// </summary>
    [MaxLength(255)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets its password: a secret (a credential file, an environment variable), never a settings file.
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the connection is encrypted.
    /// </summary>
    public bool UseTls { get; set; } = true;

    /// <summary>
    /// Gets or sets the PEM file with the certificates of the authority that issued the broker's certificate; empty means
    /// the authorities the system trusts.
    /// </summary>
    public string CertificateAuthorityPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether a broker is configured.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);

    /// <summary>
    /// Reads the certificates of <see cref="CertificateAuthorityPath"/>.
    /// </summary>
    /// <returns>The certificates, at least one.</returns>
    /// <exception cref="CryptographicException">The file holds none.</exception>
    public X509Certificate2Collection ReadAuthority()
    {
        var authority = new X509Certificate2Collection();
        authority.ImportFromPemFile(CertificateAuthorityPath);
        return authority.Count > 0 ? authority : throw new CryptographicException("The file holds no certificate.");
    }
}

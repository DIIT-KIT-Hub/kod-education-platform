using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// The channel between a web process and the authentication server (<c>Authentication:Server</c>): mutual TLS under one
/// authority. A process that does everything itself needs none of it.
/// </summary>
public sealed class AuthServerOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Authentication:Server";

    /// <summary>
    /// Gets or sets the address of the authentication server (a web process: <c>https://auth:8444</c>).
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets where the authentication server listens for the web processes (<c>172.30.96.30:8444</c>): an address of
    /// the network it shares with them alone.
    /// </summary>
    public string Listen { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of the certificate this process shows the other side: a client's on a web process, a
    /// server's on the authentication server.
    /// </summary>
    public string CertificatePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of that certificate's key.
    /// </summary>
    public string CertificateKeyPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of the one authority that may have issued the other side's certificate.
    /// </summary>
    public string CertificateAuthorityPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the common names of the certificates the authentication server lets in.
    /// </summary>
    public IList<string> AllowedClients { get; set; } = [];

    /// <summary>
    /// Gets or sets how many seconds a web process waits for one answer. It asks twice at most, and both must fit in the
    /// reuse interval of the refresh tokens (<see cref="Tokens.JwtOptions.RefreshTokenReuseInterval"/>, 10 s): the second gets
    /// the successor the first one made.
    /// </summary>
    [Range(1, 4)]
    public int TimeoutSeconds { get; set; } = 3;
}

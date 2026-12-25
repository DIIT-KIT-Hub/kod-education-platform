using System.ComponentModel.DataAnnotations;

namespace ODC.Processing.Options;

/// <summary>
/// The mutual TLS of the service (<c>Tls</c>): there is no other way in, so every value is needed.
/// </summary>
internal sealed class TlsOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Tls";

    /// <summary>
    /// Gets or sets the PEM file of the service's certificate.
    /// </summary>
    [Required(ErrorMessage = "Tls:CertificatePath is not set.")]
    public string CertificatePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of its key.
    /// </summary>
    [Required(ErrorMessage = "Tls:KeyPath is not set.")]
    public string KeyPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of the one authority whose clients are let in.
    /// </summary>
    [Required(ErrorMessage = "Tls:ClientAuthorityPath is not set.")]
    public string ClientAuthorityPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the common names of the clients that are let in.
    /// </summary>
    [MinLength(1, ErrorMessage = "Tls:AllowedClients names nobody.")]
    public string[] AllowedClients { get; set; } = [];
}

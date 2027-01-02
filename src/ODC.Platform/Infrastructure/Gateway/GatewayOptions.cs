using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Gateway;

/// <summary>
/// The notification gateway, the process that alone holds the bots' tokens and speaks to the messengers (<c>Gateway</c>,
/// services/gateway). Without an address the cabinet speaks to them itself.
/// </summary>
public sealed class GatewayOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Gateway";

    /// <summary>
    /// Gets or sets the address of the gateway (<c>https://gateway:8443</c>); empty: there is none.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of the certificate this process shows the gateway.
    /// </summary>
    public string ClientCertificatePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of that certificate's key.
    /// </summary>
    public string ClientCertificateKeyPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of the one authority that may have issued the gateway's certificate.
    /// </summary>
    public string CertificateAuthorityPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how many seconds a message may take. The gateway itself waits up to 20 for a messenger (a message and its
    /// second try without the button): a shorter time here would send again what was sent.
    /// </summary>
    [Range(25, 120)]
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Gets a value indicating whether the operator named a gateway.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url);
}

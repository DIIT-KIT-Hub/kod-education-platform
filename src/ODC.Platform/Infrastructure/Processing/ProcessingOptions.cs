using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// The service that parses other people's files in a process of its own (<c>Processing</c>, services/processing). Without
/// an address the cabinet encodes images and converts documents itself.
/// </summary>
public sealed class ProcessingOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Processing";

    /// <summary>
    /// Gets or sets the address of the service (<c>https://processing:8443</c>); empty: everything is done in this process.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of the certificate this process shows the service.
    /// </summary>
    public string ClientCertificatePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of that certificate's key.
    /// </summary>
    public string ClientCertificateKeyPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the PEM file of the one authority that may have issued the service's certificate.
    /// </summary>
    public string CertificateAuthorityPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how many seconds one request may take, with the waiting for a turn there.
    /// </summary>
    [Range(5, 600)]
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// Gets a value indicating whether the operator named a service.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url);
}

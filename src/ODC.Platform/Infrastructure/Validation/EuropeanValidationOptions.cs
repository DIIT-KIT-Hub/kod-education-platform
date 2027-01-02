using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// The European validation service, the process that checks a signed file by the trusted lists of the EU (<c>Validation</c>,
/// services/validation). Without an address nothing is checked by them.
/// </summary>
public sealed class EuropeanValidationOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Validation";

    /// <summary>
    /// Gets or sets the address of the service (<c>https://validation:8443</c>); empty: there is none.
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
    /// Gets or sets how many seconds the checks of one request of a person may take together. The person waits for them, and the
    /// proxy gives up on an answer after two minutes.
    /// </summary>
    [Range(5, 90)]
    public int TimeoutSeconds { get; set; } = 45;

    /// <summary>
    /// Gets a value indicating whether the operator named a service.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url);
}

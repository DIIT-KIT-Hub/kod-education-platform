using Microsoft.Extensions.Options;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// Settings of browser-side signing (section <c>Signing</c>). Only real qualified trust service providers are supported:
/// there is no test environment.
/// </summary>
public sealed class SigningOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Signing";

    /// <summary>
    /// Gets or sets the timeout of requests to CA servers.
    /// </summary>
    public int ProxyTimeoutSeconds { get; set; } = 20;

    /// <summary>
    /// Gets or sets additional CA hosts the proxy may contact (OCSP, TSP, CMP) besides the hosts of the current trust list,
    /// e.g. OCSP / TSP addresses taken from certificate extensions.
    /// </summary>
    public List<string> AllowedHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets the ports the proxy may contact (the ports of the downloaded trust list are not trusted).
    /// </summary>
    public List<int> AllowedPorts { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the server asks the CAs (OCSP, CRL) whether a signer's certificate was
    /// revoked: a certificate whose status cannot be learned is refused. Off only in Development (SigningSettings).
    /// </summary>
    public bool CheckRevocation { get; set; } = true;

    /// <summary>
    /// Gets or sets CA certificates (PEM or DER files) trusted for signers' certificates besides the trust list: a
    /// deployment's own test CA, never a production need (refused outside Development: SigningSettings).
    /// </summary>
    public List<string> AdditionalTrustAnchors { get; set; } = [];

    /// <summary>
    /// Gets or sets where the trust list (providers and CA certificates) is refreshed from.
    /// </summary>
    public TrustListOptions TrustList { get; set; } = new();

    /// <summary>
    /// Gets or sets the server-side verification of the national algorithms (ДСТУ 4145) by the IIT library.
    /// </summary>
    public IitOptions Iit { get; set; } = new();

    /// <summary>
    /// Gets or sets where the files signed with the file signing tool are kept and how much may be kept.
    /// </summary>
    [ValidateObjectMembers]
    public SignedFilesOptions SignedFiles { get; set; } = new();
}

using System.ComponentModel.DataAnnotations;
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
    /// The ports of the providers' servers the proxy contacts when <see cref="AllowedPorts"/> names none: HTTP, HTTPS,
    /// 8080 and the IIT servers' CMP ports 43221 and 43222.
    /// </summary>
    public static readonly IReadOnlyList<int> DefaultPorts = [80, 443, 8080, 43221, 43222];

    /// <summary>
    /// Gets or sets the timeout of requests to CA servers: for the relay the deadline of a whole exchange — the
    /// connection, the headers and the body — between 5 and 60 seconds (<c>EuSignProxyEndpoint.Timeout</c>), for the
    /// server's IIT library its connections, between 1 and 120.
    /// </summary>
    public int ProxyTimeoutSeconds { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many exchanges the relay of the whole server holds at once (review R3-X03): each keeps the
    /// request's body and the provider's whole answer in memory, up to some 30 MB, so the memory the relay takes is
    /// bounded whatever the number of people signing; a request that gets no turn within 5 seconds answers 503
    /// <c>relay_busy</c> (<c>RelayLane</c>). An exchange is usually a few kilobytes and takes under a second.
    /// </summary>
    [Range(1, 256)]
    public int ProxyConcurrentRequests { get; set; } = 16;

    /// <summary>
    /// Gets or sets additional CA hosts the proxy may contact (OCSP, TSP, CMP) besides the hosts of the current trust list,
    /// e.g. OCSP / TSP addresses taken from certificate extensions.
    /// </summary>
    public List<string> AllowedHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets the only ports the proxy may contact (the ports of the downloaded trust list are not trusted); none:
    /// <see cref="DefaultPorts"/>. The list is the operator's whole: <c>appsettings.json</c> names none, so a list in an
    /// override file is not merged by index with one there.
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

    /// <summary>
    /// Tells whether the proxy may contact a port: one of <see cref="AllowedPorts"/>, or of <see cref="DefaultPorts"/>
    /// when the settings name none (an empty list once refused every server, so signing failed without a word).
    /// </summary>
    /// <param name="port">The port.</param>
    /// <returns>Whether the port is allowed.</returns>
    public bool IsAllowedPort(int port) => (AllowedPorts.Count == 0 ? DefaultPorts : AllowedPorts).Contains(port);
}

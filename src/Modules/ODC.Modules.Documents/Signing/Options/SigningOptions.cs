using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// Settings of browser-side signing (section <c>Signing</c>). Only real qualified trust service providers are supported:
/// there is no test environment.
/// </summary>
public sealed class SigningOptions : IValidatableObject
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
    /// The servers of the qualified trust service providers (OCSP, TSP, CMP, CA certificates) the proxy and the server's
    /// IIT library may contact besides the hosts of the current trust list, whatever the settings say. They were the
    /// list of <c>Signing:AllowedHosts</c> in <c>appsettings.json</c>, where a list of an override file replaced them
    /// one by one by index instead of adding to them (review R7-W08): <see cref="AllowedHosts"/> now only adds.
    /// </summary>
    public static readonly IReadOnlyList<string> KnownHosts =
    [
        "czo.gov.ua", "zc.bank.gov.ua", "ca.tax.gov.ua", "acskidd.gov.ua", "ca.diia.gov.ua", "ca.informjust.ua",
        "csk.uz.gov.ua", "masterkey.ua", "ocsp.masterkey.ua", "tsp.masterkey.ua", "csk.uss.gov.ua",
        "csk.ukrsibbank.com", "acsk.privatbank.ua", "ca.sensebank.com.ua", "ca.credit-agricole.ua", "pki.pumb.ua",
        "ca.depositsign.com", "ca.vchasno.ua", "ca.mil.gov.ua", "acsk.dpsu.gov.ua", "acsk.oree.com.ua", "ca.mvs.gov.ua",
        "ca.szru.gov.ua", "canbu.bank.gov.ua", "ca.pravex.com.ua", "ca.tascombank.ua", "amokey.com.ua", "ca.edin.ua",
        "uakey.com.ua", "acsk.treasury.gov.ua", "ocsp.treasury.gov.ua", "ca.treasury.gov.ua", "ca.oschadbank.ua",
        "ca.gp.gov.ua", "va1-knedp.ssu.gov.ua", "knedp.ssu.gov.ua", "cesaris.itsway.kiev.ua", "ca.e-life.com.ua",
        "ocsp.e-life.com.ua", "tsp.e-life.com.ua", "cmp.e-life.com.ua", "ca.bankalliance.ua", "qca.ukrgasbank.com",
        "ca.monobank.ua", "ca.ngu.gov.ua", "csk.pivdenny.ua", "xca.credit-agricole.com.ua", "csk-corp.aval.ua",
    ];

    /// <summary>
    /// Gets or sets the timeout of requests to CA servers: for the relay the deadline of a whole exchange — the
    /// connection, the headers and the body — between 5 and 60 seconds (<c>EuSignRelay.Timeout</c>), for the
    /// server's IIT library its connections, between 1 and 120.
    /// </summary>
    public int ProxyTimeoutSeconds { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many exchanges the relay of the whole server holds at once (review R3-X03): each keeps the
    /// request's body and the provider's whole answer in memory, up to some 30 MB, so the memory the relay takes is
    /// bounded whatever the number of people signing; a request that gets no turn within 5 seconds answers 503
    /// <c>relay_busy</c> (<c>RelayLane</c>). The bodies are read before a turn (review R4-Z01), all of them within the
    /// memory the turns' largest bodies need. An exchange is usually a few kilobytes and takes under a second.
    /// </summary>
    [Range(1, 256)]
    public int ProxyConcurrentRequests { get; set; } = 16;

    /// <summary>
    /// Gets or sets how many of the relay's exchanges one person (the signed-in account) may hold, wait for or send the
    /// body of at once (reviews R4-Y02 = R3-Y01, R4-Z01): anyone within the rate limit could send slow exchanges and hold every turn of
    /// <see cref="ProxyConcurrentRequests"/>, so nobody else could sign; a request beyond the share answers 503
    /// <c>relay_busy</c> at once, without waiting. A signing needs one exchange at a time (the library asks the
    /// providers one after another); a few tabs signing at once stay within the default. At most
    /// <see cref="ProxyConcurrentRequests"/>.
    /// </summary>
    [Range(1, 256)]
    public int ProxyConcurrentRequestsPerPerson { get; set; } = 4;

    /// <summary>
    /// Gets or sets how many of the relay's turns all people together may hold beyond their first one each (review
    /// R4-Y02): the rest of <see cref="ProxyConcurrentRequests"/> is kept for people who hold none, so a few accounts with a
    /// slow provider cannot take the whole lane with their shares. A further request waits for its turn like any other
    /// (503 <c>relay_busy</c> after 5 seconds). Not set: a quarter of the turns (4 of 16; none of 3 or fewer). Less than
    /// <see cref="ProxyConcurrentRequests"/>.
    /// </summary>
    [Range(0, 255)]
    public int? ProxyExtraRequests { get; set; }

    /// <summary>
    /// Gets or sets how long a browser may take to send the body of a request to the relay, in seconds (review R4-Z01):
    /// it is read before the request takes a turn, and a slower one is answered 408. The largest body, 10 MB of Base64
    /// text, passes in 30 seconds at about 3 Mbit/s; the usual ones are kilobytes.
    /// </summary>
    [Range(5, 300)]
    public int ProxyReadTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets how long the relay may take to write a provider's answer to the browser, in seconds (review R4-Y02):
    /// a browser that reads it slower gets its connection ended, and the exchange's turn and the answer it held in
    /// memory are given back. An answer of 20 MB needs some 27 MB of Base64 text, which 30 seconds pass at about
    /// 7 Mbit/s; the usual answers are kilobytes.
    /// </summary>
    [Range(5, 300)]
    public int ProxyWriteTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets additional CA hosts the proxy may contact (OCSP, TSP, CMP) besides the hosts of the current trust list
    /// and <see cref="KnownHosts"/>, e.g. OCSP / TSP addresses taken from certificate extensions. The list is the
    /// operator's whole: <c>appsettings.json</c> names none, so a list in an override file is not merged by index with
    /// one there, and it adds to the known servers rather than replacing any of them.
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
    /// Gets or sets how many signatures of documents the server checks at once.
    /// </summary>
    [ValidateObjectMembers]
    public DocumentSignaturesOptions DocumentSignatures { get; set; } = new();

    /// <summary>
    /// Gets or sets the page where anybody signs a file of their own without an account.
    /// </summary>
    [ValidateObjectMembers]
    public PublicSigningOptions PublicTool { get; set; } = new();

    /// <summary>
    /// Tells whether the proxy may contact a port: one of <see cref="AllowedPorts"/>, or of <see cref="DefaultPorts"/>
    /// when the settings name none (an empty list once refused every server, so signing failed without a word).
    /// </summary>
    /// <param name="port">The port.</param>
    /// <returns>Whether the port is allowed.</returns>
    public bool IsAllowedPort(int port) => (AllowedPorts.Count == 0 ? DefaultPorts : AllowedPorts).Contains(port);

    /// <summary>
    /// Tells whether a host outside the trust list may be contacted: one of <see cref="KnownHosts"/> or of
    /// <see cref="AllowedHosts"/>, compared without regard to case.
    /// </summary>
    /// <param name="host">The host (its ASCII form).</param>
    /// <returns>Whether the host is allowed.</returns>
    public bool IsAllowedHost(string host)
        => KnownHosts.Contains(host, StringComparer.OrdinalIgnoreCase) || AllowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ProxyConcurrentRequestsPerPerson > ProxyConcurrentRequests)
        {
            // Review R4-Y02: a share above the lane would let one person hold every turn again.
            yield return new ValidationResult(
                "Signing:ProxyConcurrentRequestsPerPerson must not exceed Signing:ProxyConcurrentRequests.",
                [nameof(ProxyConcurrentRequestsPerPerson)]);
        }

        if (ProxyExtraRequests >= ProxyConcurrentRequests)
        {
            // Review R4-Y02: nothing of the lane would be kept for people who hold no turn.
            yield return new ValidationResult(
                "Signing:ProxyExtraRequests must be less than Signing:ProxyConcurrentRequests.",
                [nameof(ProxyExtraRequests)]);
        }

        if (PublicTool.ConcurrentRequestsPerAddress > PublicTool.ConcurrentRequests)
        {
            yield return new ValidationResult(
                "Signing:PublicTool:ConcurrentRequestsPerAddress must not exceed Signing:PublicTool:ConcurrentRequests.",
                [nameof(PublicTool)]);
        }
    }
}

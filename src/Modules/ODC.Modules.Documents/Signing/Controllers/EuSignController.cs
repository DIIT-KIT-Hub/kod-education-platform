using System.Net.Mime;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Signing.Controllers;

/// <summary>
/// What the signing library in the browser asks the server for: the trust list and the relay to the servers of the
/// providers. The trust list carries an entity tag, so browsers revalidate and download the 1.5 MB bundle again only after it
/// has changed.
/// </summary>
/// <remarks>
/// The services come through the constructor: an action without parameters leaves the request's body unread, and the relay
/// reads it itself, within its own deadline and memory.
/// </remarks>
/// <param name="trustList">The current trust list.</param>
/// <param name="clientFactory">The HTTP client factory.</param>
/// <param name="options">The signing options.</param>
/// <param name="antiforgery">Checks the antiforgery token.</param>
/// <param name="lane">The server's lane of the exchanges held in memory.</param>
/// <param name="loggerFactory">Makes the logger of the relay's own category.</param>
[Route("api/v1/eusign")]
[Tags("Signing")]
[ApiExplorerSettings(IgnoreApi = true)]
internal sealed class EuSignController(
    TrustListStore trustList,
    IHttpClientFactory clientFactory,
    IOptions<SigningOptions> options,
    IAntiforgery antiforgery,
    RelayLane lane,
    ILoggerFactory loggerFactory) : ApiControllerBase
{
    /// <summary>
    /// Gets the providers (<c>CAs.json</c>).
    /// </summary>
    /// <returns>The list, or 304.</returns>
    [HttpGet("providers")]
    [LongAnswer]
    public FileContentHttpResult GetProviders()
    {
        var list = trustList.Current;
        return Serve(list.Providers, MediaTypeNames.Application.Json, list.ProvidersETag, list.UpdatedAt);
    }

    /// <summary>
    /// Gets the certificates of the authorities (<c>CACertificates.p7b</c>).
    /// </summary>
    /// <returns>The bundle, or 304.</returns>
    [HttpGet("certificates")]
    [LongAnswer]
    public FileContentHttpResult GetCertificates()
    {
        var list = trustList.Current;
        return Serve(list.Certificates, "application/x-pkcs7-certificates", list.CertificatesETag, list.UpdatedAt);
    }

    /// <summary>
    /// Passes a message of the signing library to a server of a provider (<see cref="EuSignRelay"/>).
    /// </summary>
    /// <returns>The provider's answer.</returns>
    [HttpGet("proxy")]
    [HttpPost("proxy")]
    [EnableRateLimiting(RateLimitPolicies.EuSignProxy)]
    [RequestSizeLimit(EuSignRelay.MaxBodyLength)]
    [LongAnswer]
    public Task<IResult> RelayAsync() => EuSignRelay.HandleAsync(HttpContext, clientFactory, options, trustList, antiforgery, lane, loggerFactory);

    /// <summary>
    /// Returns the content with validators; conditional requests get <c>304 Not Modified</c>.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="contentType">The media type.</param>
    /// <param name="etag">The entity tag.</param>
    /// <param name="lastModified">The modification time.</param>
    /// <returns>The result.</returns>
    private FileContentHttpResult Serve(byte[] content, string contentType, string etag, DateTimeOffset lastModified)
    {
        Response.Headers.CacheControl = CachePolicies.PrivateRevalidated;
        return TypedResults.Bytes(content, contentType, lastModified: lastModified, entityTag: new EntityTagHeaderValue(etag));
    }
}

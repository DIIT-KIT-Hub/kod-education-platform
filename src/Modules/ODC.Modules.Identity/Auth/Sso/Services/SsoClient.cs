using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Calls the providers: over TLS to public addresses alone, without a proxy, redirects or cookies, within one deadline and a
/// bound on the answer. Only hosts and statuses are logged, never an address, a code, a secret or an answer.
/// </summary>
/// <param name="clients">The HTTP clients.</param>
/// <param name="throttle">Keeps repeated lines out of the log: anybody can cause them.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SsoClient(IHttpClientFactory clients, LogThrottle throttle, ILogger<SsoClient> logger)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string ClientName = "sign-in-providers";

    /// <summary>
    /// The longest answer that is read.
    /// </summary>
    public const int MaxAnswer = 1024 * 1024;

    /// <summary>
    /// The deadline of a call: the name, the connection, the request and the answer together.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Reads what a provider tells of itself: the discovery document and the keys.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The metadata, or <see langword="null"/> when they cannot be read or used.</returns>
    public async Task<SsoMetadata?> ReadMetadataAsync(string issuer, CancellationToken cancellationToken)
    {
        if (await GetAsync(SsoDocuments.DiscoveryOf(issuer), cancellationToken) is not { } discovery || SsoDocuments.ReadDiscovery(discovery, issuer) is not { } metadata)
        {
            return null;
        }

        var keys = await GetAsync(metadata.KeysEndpoint, cancellationToken) is { } listed ? SsoDocuments.ReadKeys(listed) : [];
        return keys.Count == 0 ? null : metadata with { Keys = keys };
    }

    /// <summary>
    /// Reads a document of text: the metadata of a SAML provider, whose address an administrator typed.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The text, or <see langword="null"/> when it cannot be read.</returns>
    public async Task<string?> ReadTextAsync(Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/samlmetadata+xml"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*", 0.5));
        var (status, answer) = await SendBytesAsync(request, cancellationToken);
        if (status is HttpStatusCode.OK && answer is not null)
        {
            return Encoding.UTF8.GetString(answer);
        }

        if (status is { } given)
        {
            Report(address.IdnHost, given.ToString());
        }

        return null;
    }

    /// <summary>
    /// Exchanges a code for the token of the person (RFC 6749 §4.1.3, RFC 7636 §4.5).
    /// </summary>
    /// <param name="metadata">The provider's metadata.</param>
    /// <param name="clientId">The cabinet's identifier.</param>
    /// <param name="secret">The cabinet's secret.</param>
    /// <param name="code">The code.</param>
    /// <param name="verifier">The PKCE verifier.</param>
    /// <param name="redirectUri">The address the code came to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<SsoExchange> ExchangeAsync(SsoMetadata metadata, string clientId, string secret, string code, string verifier, string redirectUri, CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = verifier,
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, metadata.TokenEndpoint);
        if (metadata.SecretInHeader)
        {
            // Each part is form-encoded first (RFC 6749 §2.3.1).
            var credentials = $"{WebUtility.UrlEncode(clientId)}:{WebUtility.UrlEncode(secret)}";
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
        }
        else
        {
            form["client_id"] = clientId;
            form["client_secret"] = secret;
        }

        request.Content = new FormUrlEncodedContent(form);
        var (status, answer) = await SendAsync(request, cancellationToken);
        if (status is HttpStatusCode.BadRequest)
        {
            // invalid_grant is the code's; anything else the provider says of a bad request is the cabinet's settings.
            return answer is { } problem && SsoDocuments.TextOf(problem, "error") == "invalid_grant" ? SsoExchange.Refused : SsoExchange.Unavailable;
        }

        if (status is not HttpStatusCode.OK)
        {
            return SsoExchange.Unavailable;
        }

        return answer is { } tokens && SsoDocuments.TextOf(tokens, "id_token") is { Length: > 0 } token ? new SsoExchange(token, IsUnavailable: false) : SsoExchange.Refused;
    }

    /// <summary>
    /// Logs a call that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host.</param>
    /// <param name="reason">The status or the kind of the failure.</param>
    /// <param name="count">The failures since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The sign-in provider {Host} did not answer as expected: {Reason} ({Count} such calls since the last line)")]
    private static partial void LogFailed(ILogger logger, string host, string reason, int count);

    /// <summary>
    /// Reads a JSON object.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The object, or <see langword="null"/>.</returns>
    private async Task<JsonElement?> GetAsync(Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        var (status, answer) = await SendAsync(request, cancellationToken);
        return status is HttpStatusCode.OK ? answer : null;
    }

    /// <summary>
    /// Sends a request and reads the whole answer.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, or <see langword="null"/> when no answer came, and the JSON object of the answer, if it is one.</returns>
    private async Task<(HttpStatusCode? Status, JsonElement? Answer)> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var (status, bytes) = await SendBytesAsync(request, cancellationToken);
        var answer = bytes is null ? null : SsoDocuments.ReadObject(bytes);
        if (status is { } given && (given != HttpStatusCode.OK || answer is null))
        {
            Report(request.RequestUri!.IdnHost, given.ToString());
        }

        return (status, answer);
    }

    /// <summary>
    /// Sends a request and reads the whole answer as it is.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status with the answer, or nothing when none came, which is logged.</returns>
    private async Task<(HttpStatusCode? Status, byte[]? Answer)> SendBytesAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var host = request.RequestUri!.IdnHost;
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ODC", null));
        try
        {
            // The client buffers the answer, up to MaxAnswer, within its deadline.
            using var response = await clients.CreateClient(ClientName).SendAsync(request, cancellationToken);
            return (response.StatusCode, await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Report(host, "Timeout");
            return (null, null);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or SocketException)
        {
            Report(host, exception.GetType().Name);
            return (null, null);
        }
    }

    /// <summary>
    /// Logs a failed call, one line a minute.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="reason">The status or the kind of the failure.</param>
    private void Report(string host, string reason)
    {
        if (throttle.Count("sso-provider") is { } count)
        {
            LogFailed(logger, host, reason, count);
        }
    }
}

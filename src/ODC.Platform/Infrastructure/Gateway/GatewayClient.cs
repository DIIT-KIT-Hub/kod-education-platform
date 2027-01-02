using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ODC.Channels.Core.Protocol;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Processing.Core.Protocol;

namespace ODC.Platform.Infrastructure.Gateway;

/// <summary>
/// Asks the notification gateway and takes its answer within a time and a size. It throws only when the caller gives up: a
/// gateway that is down, slow or answers something else is an answer with the status 0, with the cause in the log. It knows
/// nothing of the messengers: another one is another address and another pair of records.
/// </summary>
/// <param name="clients">Makes the client of the gateway.</param>
/// <param name="options">The settings.</param>
/// <param name="throttle">Keeps a failure that repeats from filling the log.</param>
/// <param name="logger">The logger.</param>
public sealed partial class GatewayClient(IHttpClientFactory clients, IOptions<GatewayOptions> options, LogThrottle throttle, ILogger<GatewayClient> logger)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string HttpClientName = "gateway";

    /// <summary>
    /// How long the readiness waits for the gateway.
    /// </summary>
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Asks the gateway, within the usual time (<see cref="GatewayOptions.TimeoutSeconds"/>).
    /// </summary>
    /// <typeparam name="TRequest">The type of the request.</typeparam>
    /// <typeparam name="TBody">The type of the answer.</typeparam>
    /// <param name="route">The address (<see cref="GatewayRoutes"/>).</param>
    /// <param name="body">The request.</param>
    /// <param name="cancellationToken">The cancellation token of the caller.</param>
    /// <returns>The answer.</returns>
    public Task<GatewayAnswer<TBody>> AskAsync<TRequest, TBody>(string route, TRequest body, CancellationToken cancellationToken)
        where TBody : class
        => AskAsync<TRequest, TBody>(route, body, TimeSpan.FromSeconds(options.Value.TimeoutSeconds), cancellationToken);

    /// <summary>
    /// Asks the gateway for what it may wait for itself.
    /// </summary>
    /// <typeparam name="TRequest">The type of the request.</typeparam>
    /// <typeparam name="TBody">The type of the answer.</typeparam>
    /// <param name="route">The address (<see cref="GatewayRoutes"/>).</param>
    /// <param name="body">The request.</param>
    /// <param name="timeLimit">How long the whole exchange may take.</param>
    /// <param name="cancellationToken">The cancellation token of the caller.</param>
    /// <returns>The answer.</returns>
    public async Task<GatewayAnswer<TBody>> AskAsync<TRequest, TBody>(string route, TRequest body, TimeSpan timeLimit, CancellationToken cancellationToken)
        where TBody : class
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeLimit);

        // With its length: the gateway reads no body that does not declare one.
        using var request = CreateRequest(HttpMethod.Post, route);
        request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, GatewayJson.Options));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(GatewayJson.ContentType);
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return response.StatusCode == HttpStatusCode.OK
                ? new GatewayAnswer<TBody>((int)response.StatusCode, await ReadAsync<TBody>(response.Content, limit.Token))
                : new GatewayAnswer<TBody>((int)response.StatusCode, null, OutcomeOf(response), response.Headers.RetryAfter?.Delta);
        }
        catch (Exception exception) when (IsFailure(exception) || exception is JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (throttle.Count($"gateway:{route}") is { } count)
            {
                LogUnavailable(route, count, exception);
            }

            return new GatewayAnswer<TBody>(0);
        }
    }

    /// <summary>
    /// Asks the gateway whether it answers.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    public async Task<bool> IsAliveAsync(CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestCheck);
        using var request = CreateRequest(HttpMethod.Get, GatewayRoutes.Health);
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return response.StatusCode == HttpStatusCode.OK;
        }
        catch (Exception exception) when (IsFailure(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
    }

    /// <summary>
    /// Whether an exception tells that the gateway cannot be reached or spoken with.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsFailure(Exception exception)
        => exception is HttpRequestException or IOException or OperationCanceledException or AuthenticationException or CryptographicException or UnauthorizedAccessException;

    /// <summary>
    /// Reads why the gateway gave no result.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The reason, if it names one.</returns>
    private static string? OutcomeOf(HttpResponseMessage response)
        => response.Headers.TryGetValues(ProcessingHeaders.Outcome, out var values) ? string.Join(',', values) : null;

    /// <summary>
    /// Reads an answer whose length is declared and within the limit; no more is taken than declared.
    /// </summary>
    /// <typeparam name="TBody">The type of the answer.</typeparam>
    /// <param name="content">The body of the answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="JsonException">It is not one of the protocol.</exception>
    private static async Task<TBody> ReadAsync<TBody>(HttpContent content, CancellationToken cancellationToken)
        where TBody : class
    {
        if (content.Headers.ContentLength is not { } length || length is <= 0 or > GatewayLimits.MaxBody)
        {
            throw new JsonException("The answer declares no length, or one beyond the limit.");
        }

        var data = new byte[length];
        await using var body = await content.ReadAsStreamAsync(cancellationToken);
        await body.ReadExactlyAsync(data, cancellationToken);
        return JsonSerializer.Deserialize<TBody>(data, GatewayJson.Options) ?? throw new JsonException("The answer is empty.");
    }

    /// <summary>
    /// Begins a request: HTTP/2 and nothing less, with the trace of the work it belongs to.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="route">The address.</param>
    /// <returns>The request.</returns>
    private HttpRequestMessage CreateRequest(HttpMethod method, string route)
    {
        var request = new HttpRequestMessage(method, new Uri(new Uri(options.Value.Url), route))
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        if (OdcTelemetry.CurrentTraceId() is { } trace)
        {
            request.Headers.Add(ProcessingHeaders.TraceId, trace);
        }

        return request;
    }

    /// <summary>
    /// Logs a gateway that cannot be reached or understood.
    /// </summary>
    /// <param name="route">The address asked.</param>
    /// <param name="count">How many such failures since the last line.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The notification gateway (Gateway:Url) did not answer {Route} ({Count} since the last such line)")]
    private partial void LogUnavailable(string route, int count, Exception exception);
}

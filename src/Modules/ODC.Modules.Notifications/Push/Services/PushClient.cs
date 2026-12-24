using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Modules.Notifications.Push.Options;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// Sends one encrypted message to one browser through its push service (RFC 8030): to an allowed host at a public address over
/// TLS, within one deadline, and nothing of the answer read but its status. Only the host is ever logged: whoever knows the
/// rest of the address could write to the browser.
/// </summary>
/// <param name="clients">The HTTP clients.</param>
/// <param name="options">The contact and the allowed hosts.</param>
/// <param name="keys">The key of the cabinet.</param>
/// <param name="pauses">The push services left alone for a while.</param>
/// <param name="throttle">Keeps a failure that repeats from filling the log.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class PushClient(
    IHttpClientFactory clients,
    IOptions<PushOptions> options,
    VapidKeys keys,
    ChannelPauses pauses,
    LogThrottle throttle,
    TimeProvider time,
    ILogger<PushClient> logger)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string ClientName = "web-push";

    /// <summary>
    /// The deadline of a message: the name, the connection, the request and the answer together.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a push service keeps a message for a browser that is not running, in seconds: a day.
    /// </summary>
    private const int KeepSeconds = 86_400;

    /// <summary>
    /// Sends a message.
    /// </summary>
    /// <param name="subscription">The browser.</param>
    /// <param name="payload">The message.</param>
    /// <param name="topic">A message waiting at the push service is replaced by a newer one of the same topic.</param>
    /// <param name="cancellationToken">The cancellation token of the server's stop or of the request.</param>
    /// <returns>How it ended.</returns>
    public async Task<PushOutcome> SendAsync(PushSubscription subscription, byte[] payload, string topic, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        // Asked again at every message: the operator may have taken a host off the list since.
        if (options.Value.Subject is not { Length: > 0 } subject || PushAddress.Find(subscription.Endpoint, options.Value.ListHosts()) is not { } uri)
        {
            return PushOutcome.Refused;
        }

        if (pauses.IsPaused(uri.IdnHost))
        {
            return PushOutcome.Unavailable;
        }

        var key = await keys.GetAsync(cancellationToken);
        using var deadline = new CancellationTokenSource(Timeout, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        try
        {
            using var request = Compose(uri, subscription, payload, topic, key, subject);
            using var response = await clients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token);
            return Judge(uri.IdnHost, response);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable(uri.IdnHost, "timeout");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or SocketException)
        {
            return Unavailable(uri.IdnHost, exception.GetType().Name);
        }
    }

    /// <summary>
    /// Logs a message that did not get through.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The push service.</param>
    /// <param name="reason">The status or the kind of failure.</param>
    /// <param name="count">How many such failures since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service {Host} did not take a notification: {Reason} ({Count} since the last such line)")]
    private static partial void LogFailed(ILogger logger, string host, string reason, int count);

    /// <summary>
    /// Reads the outcome from the status.
    /// </summary>
    /// <param name="host">The push service.</param>
    /// <param name="response">The answer.</param>
    /// <returns>The outcome.</returns>
    private PushOutcome Judge(string host, HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        if (response.IsSuccessStatusCode)
        {
            return PushOutcome.Taken;
        }

        if (status is StatusCodes.Status404NotFound or StatusCodes.Status410Gone)
        {
            return PushOutcome.Gone;
        }

        var reason = status.ToString(CultureInfo.InvariantCulture);
        if (status is StatusCodes.Status429TooManyRequests or >= 500)
        {
            return Unavailable(host, reason, response.Headers.RetryAfter?.Delta);
        }

        Report(host, reason);
        return PushOutcome.Refused;
    }

    /// <summary>
    /// Leaves a push service alone for a while.
    /// </summary>
    /// <param name="host">The push service.</param>
    /// <param name="reason">The status or the kind of failure.</param>
    /// <param name="wait">How long it asked to wait, if it did.</param>
    /// <returns><see cref="PushOutcome.Unavailable"/>.</returns>
    private PushOutcome Unavailable(string host, string reason, TimeSpan? wait = null)
    {
        pauses.Pause(host, wait);
        Report(host, reason);
        return PushOutcome.Unavailable;
    }

    /// <summary>
    /// Logs a failure, one line a minute per push service.
    /// </summary>
    /// <param name="host">The push service.</param>
    /// <param name="reason">The status or the kind of failure.</param>
    private void Report(string host, string reason)
    {
        if (throttle.Count($"web-push:{host}") is { } count)
        {
            LogFailed(logger, host, reason, count);
        }
    }

    /// <summary>
    /// Writes the request.
    /// </summary>
    /// <param name="uri">The address.</param>
    /// <param name="subscription">The browser.</param>
    /// <param name="payload">The message.</param>
    /// <param name="topic">The topic.</param>
    /// <param name="key">The key of the cabinet.</param>
    /// <param name="subject">The contact of whoever runs the cabinet.</param>
    /// <returns>The request.</returns>
    private HttpRequestMessage Compose(Uri uri, PushSubscription subscription, byte[] payload, string topic, VapidKey key, string subject)
    {
        var body = PushEncryption.Encrypt(payload, PushKeys.Read(subscription.P256dh), PushKeys.Read(subscription.Auth));
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Headers.ContentEncoding.Add("aes128gcm");
        var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
        var token = key.Sign(uri.GetLeftPart(UriPartial.Authority), subject, time.GetUtcNow());
        request.Headers.Authorization = new AuthenticationHeaderValue("vapid", $"t={token}, k={key.PublicKey}");
        request.Headers.Add("TTL", KeepSeconds.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("Urgency", "normal");
        request.Headers.Add("Topic", topic);
        return request;
    }
}

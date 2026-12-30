using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Options;
using ODC.Platform.Infrastructure.Net;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// Sends one delivery: a signed POST to a public address over TLS, within one deadline for everything, and nothing of the
/// answer kept but its status.
/// </summary>
/// <param name="clients">The HTTP clients.</param>
/// <param name="options">The allowed ports.</param>
/// <param name="time">The clock.</param>
internal sealed class WebhookClient(IHttpClientFactory clients, IOptions<WebhookOptions> options, TimeProvider time)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string ClientName = "webhooks";

    /// <summary>
    /// How much of an answer is read, so the connection can be used again; the rest is dropped with the connection.
    /// </summary>
    public const int ReadBytes = 4096;

    /// <summary>
    /// The deadline of an attempt: the name, the connection, the request and the answer together.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Sends a delivery.
    /// </summary>
    /// <param name="address">The webhook's address.</param>
    /// <param name="secret">The webhook's secret.</param>
    /// <param name="delivery">The delivery.</param>
    /// <param name="cancellationToken">The cancellation token of the server's stop.</param>
    /// <returns>The outcome.</returns>
    public async Task<WebhookOutcome> SendAsync(string address, string secret, WebhookDelivery delivery, CancellationToken cancellationToken)
    {
        // Asked again at every attempt: the operator may have closed a port since.
        if (WebhookAddress.Find(address, options.Value.ListPorts()) is not { } uri)
        {
            return new WebhookOutcome(null, WebhookFailure.AddressRefused);
        }

        using var deadline = new CancellationTokenSource(Timeout, time);
        var connection = new WebhookConnection();
        using var either = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        try
        {
            using var request = Compose(uri, secret, delivery);
            connection.Follow(request);
            using var response = await clients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token);
            var status = (int)response.StatusCode;
            await SkipBodyAsync(response, either.Token);
            return new WebhookOutcome(status, response.IsSuccessStatusCode ? null : WebhookFailure.Status);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new WebhookOutcome(null, connection.IsOpening ? WebhookFailure.Connection : WebhookFailure.Timeout);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or System.Net.Sockets.SocketException)
        {
            return new WebhookOutcome(null, IsRefusedAddress(exception) ? WebhookFailure.AddressRefused : WebhookFailure.Connection);
        }
    }

    /// <summary>
    /// Whether the connection was refused for its address.
    /// </summary>
    /// <param name="exception">The failure (the HTTP client may wrap the one of the connection).</param>
    /// <returns>The result.</returns>
    private static bool IsRefusedAddress(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is AddressRefusedException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reads the beginning of an answer and forgets it. The status has decided the attempt by then, so a body that breaks off or
    /// never ends changes nothing (review R10-E03: a server that took the event got it ten times and lost the webhook).
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task SkipBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            _ = await body.ReadAtLeastAsync(new byte[ReadBytes], ReadBytes, throwOnEndOfStream: false, cancellationToken);
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException or System.Net.Sockets.SocketException)
        {
            // The connection is dropped with the answer.
        }
    }

    /// <summary>
    /// Writes the request of a delivery.
    /// </summary>
    /// <param name="uri">The address.</param>
    /// <param name="secret">The secret.</param>
    /// <param name="delivery">The delivery.</param>
    /// <returns>The request.</returns>
    private HttpRequestMessage Compose(Uri uri, string secret, WebhookDelivery delivery)
    {
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds();
        var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(delivery.Payload, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ODC-Webhooks", null));
        request.Headers.Add("ODC-Event", delivery.EventType);
        request.Headers.Add("ODC-Delivery", delivery.Id.ToString());
        request.Headers.Add("ODC-Timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("ODC-Signature", WebhookSignature.Sign(secret, timestamp, delivery.Payload));
        return request;
    }
}

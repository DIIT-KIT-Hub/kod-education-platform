using System.Net;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// Whether the connection an attempt of a delivery asked for is still being opened. When the deadline runs out the client says
/// only that it was cancelled, whether a name was still looked up, a host did not answer the connection or TLS, or the other
/// system took the request and kept silent; the first three are a failed connection for whoever reads the log of deliveries.
/// </summary>
internal sealed class WebhookConnection
{
    /// <summary>
    /// Where a request carries its connection.
    /// </summary>
    private static readonly HttpRequestOptionsKey<WebhookConnection> Key = new("odc.webhook-connection");

    /// <summary>
    /// Whether a connection was begun and is not ready yet (written by the connection, read by the attempt).
    /// </summary>
    private volatile bool _isOpening;

    /// <summary>
    /// Gets a value indicating whether a connection was begun for the request and is not ready yet: the name, the network and
    /// TLS. A request over a connection opened earlier begins none.
    /// </summary>
    public bool IsOpening => _isOpening;

    /// <summary>
    /// Creates the handler of the webhooks' client. The address is typed by a person, so the client goes nowhere a server must
    /// not go (SSRF): no proxy, no redirect to follow, and the caller's connection, which checks the very address connected to.
    /// </summary>
    /// <param name="connect">Connects to a public address.</param>
    /// <returns>The handler.</returns>
    public static SocketsHttpHandler CreateHandler(Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> connect)
        => new()
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectCallback = (context, cancellationToken) =>
            {
                Mark(context.InitialRequestMessage, isOpening: true);
                return connect(context, cancellationToken);
            },
            MaxResponseHeadersLength = 16,
            PlaintextStreamFilter = static (context, _) =>
            {
                // Called once TLS is agreed on: from here on it is the other system that answers or does not.
                Mark(context.InitialRequestMessage, isOpening: false);
                return ValueTask.FromResult(context.PlaintextStream);
            },
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            UseCookies = false,
            UseProxy = false,
        };

    /// <summary>
    /// Follows the connection of a request.
    /// </summary>
    /// <param name="request">The request.</param>
    public void Follow(HttpRequestMessage request)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Options.Set(Key, this);
    }

    /// <summary>
    /// Records how far the connection of a request is.
    /// </summary>
    /// <param name="request">The request that asked for the connection.</param>
    /// <param name="isOpening">Whether it is still being opened.</param>
    private static void Mark(HttpRequestMessage request, bool isOpening)
    {
        if (request.Options.TryGetValue(Key, out var connection))
        {
            connection._isOpening = isOpening;
        }
    }
}

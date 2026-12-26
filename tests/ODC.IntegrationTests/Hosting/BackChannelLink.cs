using ODC.Platform.Infrastructure.Identity.BackChannel;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// The wire between the web process and the authentication server: it carries what the web process's HTTP client sends to
/// the other host in memory, counts the renewals, and fails as a real one does while the server is down or when an answer is
/// lost on the way. The client's own connection rules (the certificates) are bypassed with its handler; they are tested over
/// real TLS by <c>BackChannelListenerTests</c>.
/// </summary>
internal sealed class BackChannelLink
{
    /// <summary>
    /// The authentication server, or <see langword="null"/> while it is down.
    /// </summary>
    private HttpMessageInvoker? _server;

    /// <summary>
    /// The renewals sent, the lost and the refused ones too.
    /// </summary>
    private int _renewals;

    /// <summary>
    /// Whether the answer of the next renewal is lost (1) or not (0).
    /// </summary>
    private int _losesNextAnswer;

    /// <summary>
    /// Gets how many renewals the web process has sent.
    /// </summary>
    public int Renewals => Volatile.Read(ref _renewals);

    /// <summary>
    /// Gets a value indicating whether an answer still waits to be lost.
    /// </summary>
    public bool LosesNextAnswer => Volatile.Read(ref _losesNextAnswer) == 1;

    /// <summary>
    /// Connects the wire to a server that started, or to none when it stopped.
    /// </summary>
    /// <param name="server">The server.</param>
    public void Connect(HttpMessageInvoker? server) => _server = server;

    /// <summary>
    /// Has the authentication server do the next renewal and its answer get lost.
    /// </summary>
    public void LoseNextAnswer() => Volatile.Write(ref _losesNextAnswer, 1);

    /// <summary>
    /// Creates a handler for the web process's HTTP client (the client factory disposes handlers; all of them share this
    /// wire).
    /// </summary>
    /// <returns>The handler.</returns>
    public HttpMessageHandler Handler() => new Wire(this);

    /// <summary>
    /// One handler of the client.
    /// </summary>
    /// <param name="link">The wire.</param>
    private sealed class Wire(BackChannelLink link) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var renews = request.RequestUri!.AbsolutePath == BackChannelRoutes.Renewals;
            if (renews)
            {
                Interlocked.Increment(ref link._renewals);
            }

            if (link._server is not { } server)
            {
                throw new HttpRequestException(HttpRequestError.ConnectionError, "The authentication server is down.");
            }

            var response = await server.SendAsync(request, cancellationToken);
            if (!renews || Interlocked.Exchange(ref link._losesNextAnswer, 0) == 0)
            {
                return response;
            }

            // The server has finished its work once its whole answer is here.
            using (response)
            {
                _ = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            }

            throw new HttpRequestException(HttpRequestError.ResponseEnded, "The connection broke before the answer arrived.");
        }
    }
}

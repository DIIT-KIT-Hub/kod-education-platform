using System.Collections.Concurrent;
using System.Net;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// The servers of the certification authorities (OCSP, TSP, CMP) as the signing relay sees them: every request that
/// leaves the cabinet is recorded, and the answer is what the test set (by default 200 with the bytes <c>answer</c>).
/// The relay's HTTP client gets a handler of its own from <see cref="Handler"/> (the client factory disposes handlers),
/// all of them sharing this state.
/// </summary>
public sealed class CaServers
{
    /// <summary>
    /// The host of the fake servers (allowed through <c>Signing:AllowedHosts</c>).
    /// </summary>
    public const string Host = "ca.example.test";

    /// <summary>
    /// The requests received, in order.
    /// </summary>
    private readonly ConcurrentQueue<Received> _received = new();

    /// <summary>
    /// Gets or sets how the servers answer; an exception thrown here is a server that cannot be reached.
    /// </summary>
    public Func<HttpRequestMessage, HttpResponseMessage> Answer { get; set; } = Answers.Ok;

    /// <summary>
    /// Gets the requests received for a path (each test uses paths of its own).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The requests.</returns>
    public IReadOnlyList<Received> To(string path) => [.. _received.Where(r => r.Address.AbsolutePath == path)];

    /// <summary>
    /// Gets every request received.
    /// </summary>
    /// <returns>The requests.</returns>
    public IReadOnlyList<Received> All() => [.. _received];

    /// <summary>
    /// Creates a handler for the relay's HTTP client.
    /// </summary>
    /// <returns>The handler.</returns>
    public HttpMessageHandler Handler() => new Server(this);

    /// <summary>
    /// A request that reached a server.
    /// </summary>
    /// <param name="Method">The method.</param>
    /// <param name="Address">The address.</param>
    /// <param name="ContentType">The media type of the body, or null.</param>
    /// <param name="Body">The body (empty for GET).</param>
    public sealed record Received(HttpMethod Method, Uri Address, string? ContentType, byte[] Body);

    /// <summary>
    /// Ready answers.
    /// </summary>
    public static class Answers
    {
        /// <summary>
        /// 200 with the bytes of <c>answer</c>.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The answer.</returns>
        public static HttpResponseMessage Ok(HttpRequestMessage request)
            => new(HttpStatusCode.OK) { Content = new ByteArrayContent("answer"u8.ToArray()) };
    }

    /// <summary>
    /// One handler of the relay's client.
    /// </summary>
    /// <param name="servers">The shared state.</param>
    private sealed class Server(CaServers servers) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            servers._received.Enqueue(new Received(request.Method, request.RequestUri!, request.Content?.Headers.ContentType?.MediaType, body));
            return servers.Answer(request);
        }
    }
}

using System.Net;
using System.Text;

namespace ODC.Modules.Notifications.UnitTests.Delivery;

/// <summary>
/// Stands in for every server outside the cabinet: remembers what was sent and answers as a test says.
/// </summary>
internal sealed class OutsideServers : HttpMessageHandler, IHttpClientFactory
{
    /// <summary>
    /// Gets what was sent.
    /// </summary>
    public List<Call> Calls { get; } = [];

    /// <summary>
    /// Gets or sets the answer to a request: its status and body.
    /// </summary>
    public Func<Call, (HttpStatusCode Status, string Body)> Answer { get; set; } = static _ => (HttpStatusCode.Created, string.Empty);

    /// <summary>
    /// Gets the headers of every answer.
    /// </summary>
    public Dictionary<string, string> AnswerHeaders { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets a value indicating whether the servers do not answer at all.
    /// </summary>
    public bool AreDown { get; set; }

    /// <inheritdoc />
    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = request.Headers.ToDictionary(static h => h.Key, static h => string.Join(' ', h.Value), StringComparer.OrdinalIgnoreCase);
        var call = new Call(request.RequestUri!, headers, await request.Content!.ReadAsByteArrayAsync(cancellationToken));
        lock (Calls)
        {
            Calls.Add(call);
        }

        if (AreDown)
        {
            throw new HttpRequestException("No answer.");
        }

        var (status, body) = Answer(call);
        var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
        foreach (var (name, value) in AnswerHeaders)
        {
            response.Headers.Add(name, value);
        }

        return response;
    }

    /// <summary>
    /// A request that was sent.
    /// </summary>
    /// <param name="Address">The address.</param>
    /// <param name="Headers">The headers.</param>
    /// <param name="Body">The body.</param>
    internal sealed record Call(Uri Address, IReadOnlyDictionary<string, string> Headers, byte[] Body)
    {
        /// <summary>
        /// Gets the body as text.
        /// </summary>
        public string Text => Encoding.UTF8.GetString(Body);
    }
}

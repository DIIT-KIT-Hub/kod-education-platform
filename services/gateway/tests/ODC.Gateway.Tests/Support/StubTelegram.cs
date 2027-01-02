using System.Net;
using System.Text;
using System.Text.Json;

namespace ODC.Gateway.Tests.Support;

/// <summary>
/// Stands in for the Bot API: remembers what it was asked and answers as a test says.
/// </summary>
internal sealed class StubTelegram : HttpMessageHandler
{
    /// <summary>
    /// Gets what it was asked.
    /// </summary>
    public List<(Uri Address, string Body)> Calls { get; } = [];

    /// <summary>
    /// Gets or sets the answer to a request.
    /// </summary>
    public Func<string, CancellationToken, Task<(HttpStatusCode Status, string Body)>> Answer { get; set; }
        = static (_, _) => Task.FromResult((HttpStatusCode.OK, """{"ok":true,"result":[]}"""));

    /// <summary>
    /// Answers every request alike.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="body">The body.</param>
    public void Always(HttpStatusCode status, string body) => Answer = (_, _) => Task.FromResult((status, body));

    /// <summary>
    /// The body of a request as JSON.
    /// </summary>
    /// <param name="index">Which one.</param>
    /// <returns>The body.</returns>
    public JsonElement Body(int index) => JsonElement.Parse(Calls[index].Body);

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = await request.Content!.ReadAsStringAsync(cancellationToken);
        lock (Calls)
        {
            Calls.Add((request.RequestUri!, body));
        }

        var (status, answer) = await Answer(body, cancellationToken);
        return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
    }
}

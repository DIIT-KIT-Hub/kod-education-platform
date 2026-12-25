using System.Net;
using System.Net.Sockets;
using System.Text;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Security;
using ODC.Processing.Tests.Support;

namespace ODC.Processing.Tests.Hosting;

/// <summary>
/// Who may speak with the service: the named clients of the one authority, and nobody else, not even about its health.
/// </summary>
public sealed class ClientCertificateTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_named_clients_are_let_in()
    {
        await using var service = await RunningService.StartAsync();

        string[] names = ["odc-web", "odc-worker"];
        foreach (var name in names)
        {
            using var client = service.Allowed(name);
            using var response = await client.GetAsync(new Uri(ProcessingRoutes.Health, UriKind.Relative), Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Everybody_else_gets_no_answer()
    {
        await using var service = await RunningService.StartAsync();
        using var stranger = TestCertificates.Authority("ODC test authority");
        (string What, (string Certificate, string Key)? Shown)[] attempts =
        [
            ("nothing", null),
            ("a certificate of its own", TestCertificates.Issue(null, "CN=odc-web", PinnedAuthority.ClientUsage)),
            ("another authority of the same name", TestCertificates.Issue(stranger, "CN=odc-web", PinnedAuthority.ClientUsage)),
            ("a name that is not allowed", TestCertificates.Issue(service.Authority, "CN=rabbitmq", PinnedAuthority.ClientUsage)),
            ("a name in other letters", TestCertificates.Issue(service.Authority, "CN=ODC-WEB", PinnedAuthority.ClientUsage)),
            ("two names", TestCertificates.Issue(service.Authority, "CN=odc-web, CN=rabbitmq", PinnedAuthority.ClientUsage)),
            ("a server's certificate", TestCertificates.Issue(service.Authority, "CN=odc-web", PinnedAuthority.ServerUsage)),
            ("a certificate whose time is over", TestCertificates.Issue(service.Authority, "CN=odc-web", PinnedAuthority.ClientUsage, isExpired: true)),
        ];

        foreach (var (what, shown) in attempts)
        {
            using var client = service.Client(shown);
            Assert.True(await IsRefusedAsync(client), what);
        }
    }

    [Fact]
    public async Task Without_TLS_there_is_nothing()
    {
        await using var service = await RunningService.StartAsync();
        using var socket = new TcpClient();
        await socket.ConnectAsync(IPAddress.Loopback, service.Port, Token);
        var stream = socket.GetStream();
        await stream.WriteAsync("GET /health/live HTTP/1.1\r\nHost: localhost\r\n\r\n"u8.ToArray(), Token);

        var answer = new byte[256];
        var length = 0;
        try
        {
            length = await stream.ReadAsync(answer, Token);
        }
        catch (IOException)
        {
            // The connection was reset: no answer either.
        }

        Assert.DoesNotContain("HTTP/1.1 200", Encoding.ASCII.GetString(answer, 0, length), StringComparison.Ordinal);
    }

    [Fact]
    public async Task There_are_three_addresses_and_no_other_method_of_them()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(HttpMethod.Get, "/"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(HttpMethod.Post, "/v1/texts"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(HttpMethod.Get, "/v1/images/../../etc/passwd"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await StatusAsync(HttpMethod.Get, ProcessingRoutes.Images));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await StatusAsync(HttpMethod.Put, ProcessingRoutes.DocxToPdf));

        async Task<HttpStatusCode> StatusAsync(HttpMethod method, string path)
        {
            using var request = new HttpRequestMessage(method, path) { Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionExact };
            using var response = await client.SendAsync(request, Token);
            return response.StatusCode;
        }
    }

    /// <summary>
    /// Whether the service refuses a client: the connection breaks, or the answer is 403.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <returns>Whether it is refused.</returns>
    private static async Task<bool> IsRefusedAsync(HttpClient client)
    {
        try
        {
            using var response = await client.GetAsync(new Uri(ProcessingRoutes.Health, UriKind.Relative), Token);
            return response.StatusCode == HttpStatusCode.Forbidden;
        }
        catch (HttpRequestException)
        {
            return true;
        }
    }
}

using System.Net;
using ODC.Channels.Core.Protocol;
using ODC.Gateway.Tests.Support;
using ODC.Processing.Core.Security;

namespace ODC.Gateway.Tests.Hosting;

/// <summary>
/// Who may speak with the gateway: the named clients of the one authority, and nobody else, not even about its health.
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

        string[] names = ["odc-worker", "odc"];
        foreach (var name in names)
        {
            using var client = service.Allowed(name);
            using var response = await client.GetAsync(new Uri(GatewayRoutes.Health, UriKind.Relative), Token);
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
            ("a certificate of its own", TestCertificates.Issue(null, "CN=odc-worker", PinnedAuthority.ClientUsage)),
            ("another authority of the same name", TestCertificates.Issue(stranger, "CN=odc-worker", PinnedAuthority.ClientUsage)),
            ("a name that is not allowed", TestCertificates.Issue(service.Authority, "CN=odc-web", PinnedAuthority.ClientUsage)),
            ("a server's certificate", TestCertificates.Issue(service.Authority, "CN=odc-worker", PinnedAuthority.ServerUsage)),
            ("a certificate whose time is over", TestCertificates.Issue(service.Authority, "CN=odc-worker", PinnedAuthority.ClientUsage, isExpired: true)),
        ];

        foreach (var (what, shown) in attempts)
        {
            using var client = service.Client(shown);
            Assert.True(await IsRefusedAsync(client), what);
        }

        Assert.Empty(service.Telegram.Calls);
    }

    [Fact]
    public async Task There_are_three_addresses_and_no_other_method_of_them()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(HttpMethod.Get, "/"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(HttpMethod.Post, "/v1/telegram"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await StatusAsync(HttpMethod.Get, GatewayRoutes.TelegramUpdates));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await StatusAsync(HttpMethod.Put, GatewayRoutes.TelegramMessages));

        async Task<HttpStatusCode> StatusAsync(HttpMethod method, string path)
        {
            using var request = new HttpRequestMessage(method, path) { Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionExact };
            using var response = await client.SendAsync(request, Token);
            return response.StatusCode;
        }
    }

    /// <summary>
    /// Whether the gateway refuses a client: the connection breaks, or the answer is 403.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <returns>Whether it is refused.</returns>
    private static async Task<bool> IsRefusedAsync(HttpClient client)
    {
        try
        {
            using var response = await client.GetAsync(new Uri(GatewayRoutes.Health, UriKind.Relative), Token);
            return response.StatusCode == HttpStatusCode.Forbidden;
        }
        catch (HttpRequestException)
        {
            return true;
        }
    }
}

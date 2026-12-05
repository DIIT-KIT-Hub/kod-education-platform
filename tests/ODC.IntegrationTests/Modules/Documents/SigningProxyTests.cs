using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The relay of the signing library (<c>/api/v1/eusign/proxy</c>) against fake servers of a certification authority
/// (<see cref="CaServers"/>): it passes the library's Base64 messages to a named provider host and back, and refuses what
/// another site or a forged address could make of it (no antiforgery token, another media type, address literals,
/// internal or unlisted names, other ports and schemes) before anything leaves the server; a server that fails or cannot
/// be reached answers 502 / 504.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SigningProxyTests(OdcApplication app)
{
    /// <summary>
    /// The relay.
    /// </summary>
    private const string Relay = "/api/v1/eusign/proxy";

    /// <summary>
    /// The media type of the library's messages.
    /// </summary>
    private const string Base64 = "X-user/base64-data";

    [Fact]
    public async Task An_ocsp_request_goes_to_the_provider_and_its_answer_comes_back()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        const string Path = "/relay-ok/services/ocsp";

        using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}{Path}", "application/ocsp-request"), Body("ocsp-request"u8.ToArray()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Base64, response.Content.Headers.ContentType?.MediaType, ignoreCase: true);
        Assert.Equal("answer", Encoding.ASCII.GetString(Convert.FromBase64String(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))));
        var received = Assert.Single(app.CaServers.To(Path));
        Assert.Equal(HttpMethod.Post, received.Method);
        Assert.Equal("application/ocsp-request", received.ContentType);
        Assert.Equal("ocsp-request"u8.ToArray(), received.Body);
    }

    [Fact]
    public async Task A_certificate_lookup_is_relayed_as_a_get_with_the_token()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        const string Path = "/relay-get/cmp";
        var address = Address($"https://{CaServers.Host}{Path}");

        using (var request = new HttpRequestMessage(HttpMethod.Get, address))
        {
            request.Headers.Add("X-CSRF-TOKEN", client.Context!.AntiforgeryToken);
            using var response = await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // The library reads through GET too, so a GET without the token is refused as well.
        using (var forged = await client.GetAsync(address))
        {
            Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        }

        var received = Assert.Single(app.CaServers.To(Path));
        Assert.Equal(HttpMethod.Get, received.Method);
        Assert.Empty(received.Body);
    }

    [Fact]
    public async Task Nothing_the_rules_refuse_leaves_the_server()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        var before = app.CaServers.All().Count;
        var ocsp = Address($"http://{CaServers.Host}/services/ocsp/");

        // Without the antiforgery token another site could make the browser use the relay.
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, ocsp, Body("x"u8.ToArray()), antiforgery: false));

        // A media type that only contains the library's one is not it; a body that is not Base64; a content type the
        // servers do not take.
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, ocsp, Body("x"u8.ToArray(), Base64 + "-and-more")));
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, ocsp, new StringContent("not base64!", Encoding.ASCII, Base64)));
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/x", "text/html"), Body("x"u8.ToArray())));

        // Address literals, the machine itself, single-label and unlisted names, other ports and schemes, credentials.
        foreach (var address in new[]
        {
            "http://10.0.0.1/services/ocsp/",
            "http://127.0.0.1:80/",
            "http://[::1]/ocsp",
            "http://localhost/ocsp",
            "http://intranet/ocsp",
            "http://ca.example.org/services/ocsp/",
            $"http://{CaServers.Host}:8443/services/ocsp/",
            $"ftp://{CaServers.Host}/services/ocsp/",
            $"http://user:secret@{CaServers.Host}/services/ocsp/",
        })
        {
            await RefusedAsync(await client.SendAsync(HttpMethod.Post, Address(address), Body("x"u8.ToArray())));
        }

        Assert.Equal(before, app.CaServers.All().Count);
    }

    [Fact]
    public async Task A_provider_that_fails_or_cannot_be_reached_is_a_gateway_error()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        try
        {
            app.CaServers.Answer = static _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
            using (var failed = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-failed/tsp", "application/timestamp-query"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
            }

            app.CaServers.Answer = static _ => throw new HttpRequestException("No route to the provider.");
            using (var unreachable = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-down/tsp", "application/timestamp-query"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.GatewayTimeout, unreachable.StatusCode);
            }
        }
        finally
        {
            app.CaServers.Answer = CaServers.Answers.Ok;
        }
    }

    [Fact]
    public async Task Anonymous_visitors_cannot_use_the_relay()
    {
        using var client = app.CreateApiClient();
        await client.RefreshContextAsync();

        using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-anonymous/ocsp", "application/ocsp-request"), Body("x"u8.ToArray()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(app.CaServers.To("/relay-anonymous/ocsp"));
    }

    [Fact]
    public async Task The_trust_list_is_served_to_signed_in_people_and_revalidated_by_its_version()
    {
        using var anonymous = app.CreateApiClient();
        using var refused = await anonymous.GetAsync("/api/v1/eusign/providers");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        foreach (var (path, type) in new[] { ("/api/v1/eusign/providers", "application/json"), ("/api/v1/eusign/certificates", "application/x-pkcs7-certificates") })
        {
            using var first = await engineer.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal(type, first.Content.Headers.ContentType?.MediaType);
            Assert.True(first.Headers.CacheControl is { Private: true, NoCache: true, NoStore: false }, first.Headers.CacheControl?.ToString());
            Assert.NotEmpty(await first.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
            var version = first.Headers.ETag;
            Assert.NotNull(version);

            using var again = new HttpRequestMessage(HttpMethod.Get, path);
            again.Headers.IfNoneMatch.Add(version);
            using var unchanged = await engineer.Http.SendAsync(again, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        }
    }

    /// <summary>
    /// The relay's address for a destination.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <param name="contentType">The content type for the destination, or null to let the relay infer it.</param>
    /// <returns>The path and query.</returns>
    private static string Address(string destination, string? contentType = null)
        => contentType is null
            ? $"{Relay}?address={Uri.EscapeDataString(destination)}"
            : $"{Relay}?address={Uri.EscapeDataString(destination)}&contentType={Uri.EscapeDataString(contentType)}";

    /// <summary>
    /// A body as the library sends it: Base64 text.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="mediaType">The media type it is sent with.</param>
    /// <returns>The body.</returns>
    private static StringContent Body(byte[] message, string mediaType = Base64)
    {
        var content = new StringContent(Convert.ToBase64String(message), Encoding.ASCII);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
        return content;
    }

    /// <summary>
    /// Asserts that the relay refused a request.
    /// </summary>
    /// <param name="response">The response (disposed here).</param>
    /// <returns>A task.</returns>
    private static async Task RefusedAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        }
    }
}

using System.Net;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The files of the built client as the server gives them to a browser.
/// </summary>
/// <param name="app">The host with a client's folder.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ClientFilesTests(OdcApplication app)
{
    /// <summary>
    /// The files of the PDF viewer: a character map is served although its type is not a known one (else a Japanese or an
    /// old Ukrainian text of a document stays blank), kept by the browser, under the policy of the viewer's worker.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_character_map_of_the_pdf_viewer_is_served_under_the_policy_of_its_worker()
    {
        app.RequireServer();
        using var client = app.CreateApiClient();

        using var map = await client.GetAsync("/assets/pdf/1.0.0/Adobe-Japan1-UCS2.bcmap");
        var content = await map.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, map.StatusCode);
        Assert.Equal([1, 2, 3], content);
        Assert.Equal("application/octet-stream", map.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromDays(365), map.Headers.CacheControl?.MaxAge);
        Assert.StartsWith("default-src 'none'; script-src 'wasm-unsafe-eval';", Assert.Single(map.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
    }

    /// <summary>
    /// The manifest that lets a browser install the cabinet is served under its own type, and the policy of the site lets
    /// the page load it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_install_manifest_is_served_as_a_manifest()
    {
        app.RequireServer();
        using var client = app.CreateApiClient();

        using var manifest = await client.GetAsync("/manifest.webmanifest");

        Assert.Equal(HttpStatusCode.OK, manifest.StatusCode);
        Assert.Equal("application/manifest+json", manifest.Content.Headers.ContentType?.MediaType);
        Assert.Contains("manifest-src 'self'", Assert.Single(manifest.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
    }

    /// <summary>
    /// The page itself keeps its policy: the viewer needs nothing of it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_page_keeps_the_policy_of_the_site()
    {
        app.RequireServer();
        using var client = app.CreateApiClient();

        using var page = await client.GetAsync("/documents");

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var policy = Assert.Single(page.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("wasm-unsafe-eval", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("frame-src blob:", policy, StringComparison.Ordinal);
    }
}

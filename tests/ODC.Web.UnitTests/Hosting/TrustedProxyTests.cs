using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Web.Limits;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// Whose <c>X-Forwarded-For</c> the host believes (review R4-C06): the settings <c>ReverseProxy:*</c> as the real host reads
/// them, and the loopback. The limits, the audit and the sessions count and name a person by that address. The place of
/// the middleware in the pipeline is held by <c>ForwardedAddressTests</c> of the integration tests.
/// </summary>
public sealed class TrustedProxyTests
{
    /// <summary>
    /// The visitor the proxy names.
    /// </summary>
    private const string Visitor = "203.0.113.50";

    /// <summary>
    /// The proxies of the settings.
    /// </summary>
    private static readonly Dictionary<string, string?> Settings = new(StringComparer.Ordinal)
    {
        ["ReverseProxy:KnownProxies:0"] = "198.51.100.10",
        ["ReverseProxy:KnownNetworks:0"] = "10.20.0.0/16",
    };

    [Theory]
    [InlineData("198.51.100.10", Visitor)]
    [InlineData("10.20.30.40", Visitor)]
    [InlineData("127.0.0.1", Visitor)]
    [InlineData("::1", Visitor)]
    [InlineData("198.51.100.10", "192.0.2.1, " + Visitor)]
    public async Task A_trusted_proxy_names_the_visitor_and_only_the_last_address_is_its_own_word(string proxy, string forwarded)
    {
        await using var pipeline = new RealPipeline(Settings);
        var log = new RecordingLogger<UntrustedProxyMiddleware>();

        var request = await HandleAsync(pipeline, log, proxy, forwarded);

        Assert.Equal(Visitor, request.Connection.RemoteIpAddress?.ToString());
        Assert.Equal("https", request.Request.Scheme);
        Assert.Empty(log.Messages);
    }

    [Theory]
    [InlineData("198.51.100.11")]
    [InlineData("10.21.0.1")]
    [InlineData("2001:db8::1")]
    public async Task The_header_of_a_stranger_is_ignored_and_the_operator_told(string stranger)
    {
        await using var pipeline = new RealPipeline(Settings);
        var log = new RecordingLogger<UntrustedProxyMiddleware>();

        var request = await HandleAsync(pipeline, log, stranger, Visitor);

        Assert.Equal(stranger, request.Connection.RemoteIpAddress?.ToString());
        Assert.Equal("http", request.Request.Scheme);
        Assert.Contains(stranger, Assert.Single(log.Messages), StringComparison.Ordinal);
    }

    /// <summary>
    /// Passes a request through the reading of the forwarded headers, with the options of the host.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <param name="log">The log of the warning about a proxy that is not trusted.</param>
    /// <param name="sender">Who connected.</param>
    /// <param name="forwarded">The <c>X-Forwarded-For</c> they sent.</param>
    /// <returns>The request as the rest of the pipeline sees it.</returns>
    private static async Task<HttpContext> HandleAsync(RealPipeline pipeline, RecordingLogger<UntrustedProxyMiddleware> log, string sender, string forwarded)
    {
        var throttle = new LogThrottle(new FakeTimeProvider());
        var app = new ApplicationBuilder(pipeline.App.Services);
        app.UseForwardedHeaders();
        app.Use(next => new UntrustedProxyMiddleware(next, throttle, log).InvokeAsync);
        app.Run(static _ => Task.CompletedTask);
        var handle = app.Build();

        var context = new DefaultHttpContext { RequestServices = pipeline.App.Services };
        context.Request.Scheme = "http";
        context.Connection.RemoteIpAddress = IPAddress.Parse(sender);
        context.Request.Headers["X-Forwarded-For"] = forwarded;
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        await handle(context);
        return context;
    }
}

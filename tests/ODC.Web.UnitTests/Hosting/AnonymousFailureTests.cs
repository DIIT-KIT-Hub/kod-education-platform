using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Web.Hosting;
using ODC.Web.Reports;
using ODC.Web.Spa;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// What anybody can send without a sign-in to make the server fail (review PIPE-02): it is answered without an error in the
/// log, and the answer to a real failure still carries the security headers (review PIPE-07). On a real Kestrel, since the
/// in-memory test server neither limits a body nor refuses a header.
/// </summary>
public sealed class AnonymousFailureTests : IAsyncLifetime
{
    /// <summary>
    /// The content root: empty, so no settings of the host are read.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The errors of the log.
    /// </summary>
    private readonly ErrorLog _errors = new();

    /// <summary>
    /// The client; it follows no redirect, and a request that asks before it sends its body waits for the answer far
    /// longer than a loaded build server needs (the default second would send the body anyway).
    /// </summary>
    private readonly HttpClient _client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        Expect100ContinueTimeout = TimeSpan.FromSeconds(30),
    });

    /// <summary>
    /// The site.
    /// </summary>
    private WebApplication? _site;

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = _folder.Path });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(_errors);
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<LogThrottle>();
        builder.Services.Configure<HstsOptions>(static options => options.IncludeSubDomains = true);

        _site = builder.Build();
        _site.Use(static (context, next) =>
        {
            // As behind the proxy that ends TLS.
            context.Request.Scheme = "https";
            return next(context);
        });
        _site.UseExceptionHandler();
        _site.UseMiddleware<StrictTransportSecurityMiddleware>();
        _site.UseMiddleware<SecurityHeadersMiddleware>();
        _site.MapGet("/failure", static IResult () => throw new InvalidOperationException("A failure of the test"));
        _site.MapCspReports();
        _site.MapSpaFallback();
        await _site.StartAsync(TestContext.Current.CancellationToken);
        _client.BaseAddress = new Uri(_site.Urls.First());
        _client.DefaultRequestHeaders.Host = "odc.example.com";
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        if (_site is not null)
        {
            await _site.DisposeAsync();
        }

        _errors.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData("/app/%0a", "/")]
    [InlineData("/app/%0d%0aSet-Cookie:x", "/")]
    [InlineData("/app/news%7f", "/")]
    [InlineData("/app//evil.example", "/")]
    [InlineData("/app/%5Cevil.example", "/")]
    [InlineData("/app/news?page=2", "/news?page=2")]
    [InlineData("/app/%D0%BD%D0%BE%D0%B2%D0%B8%D0%BD%D0%B8", "/%D0%BD%D0%BE%D0%B2%D0%B8%D0%BD%D0%B8")]
    public async Task A_former_address_leads_only_to_a_page_of_the_site(string address, string target)
    {
        using var response = await _client.GetAsync(new Uri(address, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(target, response.Headers.Location?.OriginalString);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Empty(_errors.Messages);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_report_that_is_too_large_is_refused_without_an_error(bool chunked)
    {
        var refused = await RefusedReportAsync(new string('x', CspReports.MaxLength + 1), "application/csp-report", chunked);
        Assert.True(refused is null or HttpStatusCode.RequestEntityTooLarge, $"The answer was {refused}");
        if (!chunked)
        {
            // Its length is told in advance and the client asked before sending, so nothing was cut off.
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused);
        }

        using var accepted = await ReportAsync("[]", "application/reports+json", chunked);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.Empty(_errors.Messages);
    }

    [Theory]
    [InlineData("/failure", HttpStatusCode.InternalServerError)]
    [InlineData("/api/nothing", HttpStatusCode.NotFound)]
    public async Task An_answer_to_a_failure_carries_every_security_header(string address, HttpStatusCode status)
    {
        using var response = await _client.GetAsync(new Uri(address, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        string[] names =
        [
            "Strict-Transport-Security", "Content-Security-Policy", "Content-Security-Policy-Report-Only", "Reporting-Endpoints", "X-Content-Type-Options",
            "X-Frame-Options", "Referrer-Policy", "Permissions-Policy", "Cross-Origin-Opener-Policy", "Cross-Origin-Resource-Policy",
        ];
        Assert.All(names, name => Assert.True(response.Headers.Contains(name), name));
    }

    /// <summary>
    /// Sends a report as a browser does.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="mediaType">Its media type.</param>
    /// <param name="chunked">Whether its length is not told in advance.</param>
    /// <returns>The answer.</returns>
    private async Task<HttpResponseMessage> ReportAsync(string body, string mediaType, bool chunked)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, SecurityHeadersMiddleware.ReportPath) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        request.Headers.TransferEncodingChunked = chunked;
        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Sends a report the server must refuse. The client asks before it sends the body (`Expect: 100-continue`): the
    /// server refuses a body that is too large without reading it and ends the connection, and a client still sending
    /// then may meet a connection that was reset instead of the answer (on Linux; a proxy in front lingers for it).
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="mediaType">Its media type.</param>
    /// <param name="chunked">Whether its length is not told in advance.</param>
    /// <returns>The status of the answer; null when the server ended the connection before the answer was read.</returns>
    private async Task<HttpStatusCode?> RefusedReportAsync(string body, string mediaType, bool chunked)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, SecurityHeadersMiddleware.ReportPath) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        request.Headers.TransferEncodingChunked = chunked;
        request.Headers.ExpectContinue = true;
        try
        {
            using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);
            return response.StatusCode;
        }
        catch (HttpRequestException) when (chunked)
        {
            return null;
        }
    }

    /// <summary>
    /// A log that keeps the errors.
    /// </summary>
    private sealed class ErrorLog : ILoggerProvider, ILogger
    {
        /// <summary>
        /// The errors.
        /// </summary>
        private readonly ConcurrentQueue<string> _messages = new();

        /// <summary>
        /// Gets the errors written so far.
        /// </summary>
        public IReadOnlyCollection<string> Messages => _messages;

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => this;

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                _messages.Enqueue(formatter(state, exception));
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            // Nothing is held.
        }
    }
}

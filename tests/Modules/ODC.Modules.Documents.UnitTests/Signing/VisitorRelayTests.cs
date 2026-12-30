using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// What the visitors who sign a file of their own share of the relay: one limit of their messages for all of them, a server's
/// share of it, and one line of each kind in the log.
/// </summary>
public sealed class VisitorRelayTests
{
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 3)]
    public void All_visitors_together_have_one_limit_shared_among_the_servers(int servers, int allowed)
    {
        using var relay = Create(new RecordingLogger());
        var context = Request(servers);

        for (var sent = 0; sent < allowed; sent++)
        {
            Assert.True(relay.TryCount(context));
        }

        Assert.False(relay.TryCount(Request(servers)));
    }

    /// <summary>
    /// The operator decides how many exchanges one address may hold at once (review R6-E03).
    /// </summary>
    [Fact]
    public void One_address_holds_the_places_the_settings_give_it()
    {
        using var relay = Create(new RecordingLogger(), new PublicSigningOptions { ConcurrentRequestsPerAddress = 2 });
        using var first = relay.Lane.Join("203.0.113.7");
        using var second = relay.Lane.Join("203.0.113.7");

        using var refused = relay.Lane.Join("203.0.113.7");
        using var neighbour = relay.Lane.Join("203.0.113.8");
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Null(refused);
        Assert.NotNull(neighbour);
    }

    [Fact]
    public void The_log_never_names_the_address_of_a_visitor()
    {
        using var relay = Create(new RecordingLogger());
        using var place = relay.Lane.Join("203.0.113.7");

        Assert.NotNull(place);
        Assert.DoesNotContain("203.0.113.7", relay.Lane.Busiest()!.Value.Person, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_a_request_that_passed_the_checks_counts_among_those_of_all_visitors_r3_e04()
    {
        using var folder = new TemporaryFolder();
        var data = Directory.CreateDirectory(Path.Combine(folder.Path, "wwwroot", "lib", "eusign", "data")).FullName;
        foreach (var name in new[] { "CAs.json", "CACertificates.p7b" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "TrustList", name), Path.Combine(data, name));
        }

        using var relay = Create(new RecordingLogger());
        var options = Microsoft.Extensions.Options.Options.Create(new SigningOptions());
        var list = new TrustListStore(new WebEnvironment(folder.Path), options, NullLogger<TrustListStore>.Instance);
        var counted = 0;
        async Task<int?> SendAsync(bool isGenuine, string host)
        {
            var context = Request(servers: 1);
            context.Request.Method = HttpMethods.Get;
            context.Request.QueryString = QueryString.Create("address", $"http://{host}/services/ocsp/");
            var answer = await EuSignRelay.HandleAsync(context, new NoClients(), options, list, new Antiforgery(isGenuine), relay.Lane, relay.Logger, _ =>
            {
                counted++;
                return false;
            });
            return Assert.IsType<IStatusCodeHttpResult>(answer, exactMatch: false).StatusCode;
        }

        // A page of another site has no token, and an address of no provider is refused: neither uses up the common limit.
        Assert.Equal(StatusCodes.Status400BadRequest, await SendAsync(isGenuine: false, SigningOptions.KnownHosts[0]));
        Assert.Equal(StatusCodes.Status400BadRequest, await SendAsync(isGenuine: true, "ca.example.org"));
        Assert.Equal(0, counted);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, await SendAsync(isGenuine: true, SigningOptions.KnownHosts[0]));
        Assert.Equal(1, counted);
    }

    [Fact]
    public void The_lane_of_visitors_names_its_own_setting_in_the_log_r3_e04()
    {
        using var relay = Create(new RecordingLogger());

        Assert.Equal(4, relay.Lane.Share);
        Assert.Contains("Signing:PublicTool:ConcurrentRequests", relay.Lane.ShareSetting, StringComparison.Ordinal);
        Assert.Equal("Signing:PublicTool:ConcurrentRequests", relay.Lane.SizeSetting);
    }

    [Fact]
    public void A_visitor_cannot_fill_the_log()
    {
        var log = new RecordingLogger();
        using var relay = Create(log);

        for (var attempt = 0; attempt < 10; attempt++)
        {
            relay.Logger.Log(LogLevel.Warning, new EventId(1, "Rejected"), "rejected", null, static (state, _) => state);
        }

        relay.Logger.Log(LogLevel.Warning, new EventId(2, "Failed"), "failed", null, static (state, _) => state);
        Assert.Equal(["rejected", "failed"], log.Lines);
    }

    /// <summary>
    /// Creates the relay, with a limit of five messages unless the test gives other settings.
    /// </summary>
    /// <param name="log">Receives the lines.</param>
    /// <param name="settings">The settings of the visitors' tool.</param>
    /// <returns>The relay.</returns>
    private static VisitorRelay Create(RecordingLogger log, PublicSigningOptions? settings = null)
        => new(Microsoft.Extensions.Options.Options.Create(new SigningOptions { PublicTool = settings ?? new PublicSigningOptions { RequestsInTotal = 5 } }), TimeProvider.System, new LogThrottle(TimeProvider.System), log);

    /// <summary>
    /// A request to one of several servers.
    /// </summary>
    /// <param name="servers">The servers of the cabinet.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Request(int servers)
        => new() { RequestServices = new ServiceCollection().AddSingleton(Microsoft.Extensions.Options.Options.Create(new OrganizationOptions { Servers = servers })).BuildServiceProvider() };

    /// <summary>
    /// Clients of a relay that sends nothing.
    /// </summary>
    private sealed class NoClients : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Nothing is sent in this test.");
    }

    /// <summary>
    /// The check of the antiforgery token.
    /// </summary>
    /// <param name="isGenuine">Whether the token is right.</param>
    private sealed class Antiforgery(bool isGenuine) : IAntiforgery
    {
        /// <inheritdoc />
        public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext) => throw new NotSupportedException();

        /// <inheritdoc />
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(isGenuine);

        /// <inheritdoc />
        public void SetCookieTokenAndHeader(HttpContext httpContext) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ValidateRequestAsync(HttpContext httpContext)
            => isGenuine ? Task.CompletedTask : Task.FromException(new AntiforgeryValidationException("No token."));
    }

    /// <summary>
    /// Keeps the lines written.
    /// </summary>
    private sealed class RecordingLogger : ILogger, ILoggerFactory
    {
        /// <summary>
        /// Gets the lines.
        /// </summary>
        public List<string> Lines { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception));

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => this;

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
            // Nothing else writes here.
        }

        /// <inheritdoc />
        public void Dispose()
        {
            // Nothing to give back.
        }
    }
}

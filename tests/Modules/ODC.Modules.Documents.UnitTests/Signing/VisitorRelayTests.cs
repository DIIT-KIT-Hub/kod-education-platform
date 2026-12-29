using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

    [Fact]
    public void The_log_never_names_the_address_of_a_visitor()
    {
        using var relay = Create(new RecordingLogger());
        using var place = relay.Lane.Join("203.0.113.7");

        Assert.NotNull(place);
        Assert.DoesNotContain("203.0.113.7", relay.Lane.Busiest()!.Value.Person, StringComparison.Ordinal);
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
    /// Creates the relay with a limit of five messages.
    /// </summary>
    /// <param name="log">Receives the lines.</param>
    /// <returns>The relay.</returns>
    private static VisitorRelay Create(RecordingLogger log)
        => new(Microsoft.Extensions.Options.Options.Create(new SigningOptions { PublicTool = new PublicSigningOptions { RequestsInTotal = 5 } }), TimeProvider.System, new LogThrottle(TimeProvider.System), log);

    /// <summary>
    /// A request to one of several servers.
    /// </summary>
    /// <param name="servers">The servers of the cabinet.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Request(int servers)
        => new() { RequestServices = new ServiceCollection().AddSingleton(Microsoft.Extensions.Options.Options.Create(new OrganizationOptions { Servers = servers })).BuildServiceProvider() };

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

using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Web.Realtime;

namespace ODC.Web.UnitTests.Realtime;

/// <summary>
/// The backplane of the live messages: its settings, that it is wired only when configured, what the start says and the
/// readiness. No test talks to a real Redis.
/// </summary>
public sealed class BackplaneTests
{
    /// <summary>
    /// A password no message may repeat.
    /// </summary>
    private const string Secret = "do-not-repeat-me";

    [Theory]
    [InlineData("Production", null, true)]
    [InlineData("Production", "", true)]
    [InlineData("Production", "localhost:6379", true)]
    [InlineData("Production", "127.0.0.1:6379", true)]
    [InlineData("Production", "redis.example.gov.ua:6380,ssl=true,password=do-not-repeat-me", true)]
    [InlineData("Production", "redis.example.gov.ua:6379,password=do-not-repeat-me", false)]
    [InlineData("Production", "10.0.0.5:6379,password=do-not-repeat-me", false)]
    [InlineData("Production", "localhost:6379,redis.example.gov.ua:6379,password=do-not-repeat-me", false)]
    [InlineData("Production", "password=do-not-repeat-me", false)]
    [InlineData("Production", "redis.example.gov.ua:6380,ssl=do-not-repeat-me", false)]
    [InlineData("Development", "redis.example.gov.ua:6379,password=do-not-repeat-me", true)]
    public void Redis_on_another_machine_needs_tls_outside_development(string environment, string? connection, bool valid)
    {
        var result = Validate(environment, connection, "odc");

        Assert.Equal(valid, result.Succeeded);
        Assert.DoesNotContain(Secret, result.FailureMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("odc", true)]
    [InlineData("odc:test-2", true)]
    [InlineData("", false)]
    [InlineData("odc*", false)]
    [InlineData("odc[1]", false)]
    public void A_channel_prefix_is_a_plain_name(string prefix, bool valid)
        => Assert.Equal(valid, Validate("Production", "localhost:6379", prefix).Succeeded);

    [Fact]
    public async Task The_settings_are_read_from_their_section_and_the_log_gets_only_hosts_and_ports()
    {
        await using var services = Services("redis.example.gov.ua:6380,ssl=true,password=" + Secret).BuildServiceProvider();

        var backplane = services.GetRequiredService<RedisBackplane>();
        var connection = RedisBackplane.Read(services.GetRequiredService<IOptions<RealtimeOptions>>().Value.Redis);

        Assert.Equal("redis.example.gov.ua:6380", backplane.Servers);
        Assert.True(connection.Ssl);
        Assert.False(connection.AbortOnConnectFail);
        Assert.Equal("odc-test", connection.ChannelPrefix.ToString());
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(" ", false)]
    [InlineData("localhost:6379", true)]
    public async Task SignalR_uses_the_backplane_only_when_it_is_configured(string? connection, bool used)
    {
        var services = Services(connection);

        // The last registration of the open generic is the one SignalR gets.
        var manager = services.Last(static d => d.ServiceType == typeof(HubLifetimeManager<>)).ImplementationType;
        Assert.Equal(used, manager == typeof(RedisHubLifetimeManager<>));
        await using var provider = services.BuildServiceProvider();
        Assert.Equal(used, provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Any(static r => r.Name == "live-backplane"));
    }

    [Theory]
    [InlineData(1, null, false)]
    [InlineData(2, null, true)]
    [InlineData(2, "localhost:6379", false)]
    public async Task Several_servers_without_a_backplane_are_a_warning_at_the_start(int servers, string? connection, bool warned)
    {
        var log = new Warnings();
        var services = Services(connection);
        services.AddLogging(builder => builder.AddProvider(log));
        services.Configure<OrganizationOptions>(options => options.Servers = servers);
        await using var provider = services.BuildServiceProvider();

        BackplaneExtensions.ReportBackplane(provider);

        Assert.Equal(warned ? 1 : 0, log.Count);
    }

    [Fact]
    public async Task The_readiness_is_degraded_while_the_backplane_is_not_connected_and_keeps_its_answer_a_moment()
    {
        var clock = new FakeTimeProvider();
        var connection = new FakeConnection { Connected = true };
        var check = new BackplaneHealthCheck(connection, clock);
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(check));

        connection.Connected = false;
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(check));
        Assert.Equal(1, connection.Asked);
        clock.Advance(BackplaneHealthCheck.Keep);
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(check));

        connection.Failure = new InvalidOperationException("refused");
        clock.Advance(BackplaneHealthCheck.Keep);
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(check));
    }

    /// <summary>
    /// Asks the check.
    /// </summary>
    /// <param name="check">The check.</param>
    /// <returns>Its answer.</returns>
    private static async Task<HealthStatus> StatusAsync(BackplaneHealthCheck check)
        => (await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken)).Status;

    /// <summary>
    /// Checks settings.
    /// </summary>
    /// <param name="environment">The environment's name.</param>
    /// <param name="connection">The connection string.</param>
    /// <param name="prefix">The channel prefix.</param>
    /// <returns>The result.</returns>
    private static ValidateOptionsResult Validate(string environment, string? connection, string prefix)
        => new RealtimeSettings(new HostingEnvironment { EnvironmentName = environment })
            .Validate(null, new RealtimeOptions { Redis = new RedisBackplaneOptions { ConnectionString = connection, ChannelPrefix = prefix } });

    /// <summary>
    /// Registers SignalR as the host does.
    /// </summary>
    /// <param name="connection">The connection string of the backplane.</param>
    /// <returns>The services.</returns>
    private static ServiceCollection Services(string? connection)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [RealtimeOptions.RedisConnectionStringKey] = connection,
                ["Realtime:Redis:ChannelPrefix"] = "odc-test",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddLogging();
        services.AddHealthChecks();
        services.AddOptions<RealtimeOptions>().BindConfiguration(RealtimeOptions.SectionName);
        services.AddSignalR().AddBackplane(configuration);
        return services;
    }

    /// <summary>
    /// A connection whose state the test sets.
    /// </summary>
    private sealed class FakeConnection : IBackplaneConnection
    {
        /// <summary>
        /// Gets or sets a value indicating whether it is connected.
        /// </summary>
        public bool Connected { get; set; }

        /// <summary>
        /// Gets or sets what it fails with.
        /// </summary>
        public Exception? Failure { get; set; }

        /// <summary>
        /// Gets how often it was asked.
        /// </summary>
        public int Asked { get; private set; }

        /// <inheritdoc />
        public Task<bool> IsConnectedAsync(CancellationToken cancellationToken)
        {
            Asked++;
            return Failure is null ? Task.FromResult(Connected) : Task.FromException<bool>(Failure);
        }
    }

    /// <summary>
    /// Counts the warnings.
    /// </summary>
    private sealed class Warnings : ILoggerProvider, ILogger
    {
        /// <summary>
        /// Gets how many there were.
        /// </summary>
        public int Count { get; private set; }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => this;

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Count += logLevel == LogLevel.Warning ? 1 : 0;

        /// <inheritdoc />
        public void Dispose()
        {
            // Nothing is held.
        }
    }
}

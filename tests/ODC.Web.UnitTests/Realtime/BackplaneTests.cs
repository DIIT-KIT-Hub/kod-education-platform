using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Processing.Core.Security;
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
    [InlineData(1, null, null, true)]
    [InlineData(2, null, null, false)]
    [InlineData(1, 2, null, false)]
    [InlineData(1, 2, " ", false)]
    [InlineData(1, 2, "localhost:6379", true)]
    [InlineData(2, null, "localhost:6379", true)]
    public void Several_processes_without_a_backplane_stop_the_start(int servers, int? processes, string? connection, bool valid)
    {
        // In every environment: what a worker sends would reach nobody at all.
        var result = Validate("Development", connection, "odc", new OrganizationOptions { Servers = servers, Processes = processes });

        Assert.Equal(valid, result.Succeeded);
        if (!valid)
        {
            Assert.Contains(RealtimeOptions.RedisConnectionStringKey, result.FailureMessage, StringComparison.Ordinal);
        }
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

    [Fact]
    public void With_an_authority_named_only_a_server_it_issued_is_trusted()
    {
        using var ours = Authority("Stack");
        using var another = Authority("Stack");
        using var server = Issue(ours, "valkey", PinnedAuthority.ServerUsage);
        using var stranger = Issue(another, "valkey", PinnedAuthority.ServerUsage);
        using var client = Issue(ours, "valkey", PinnedAuthority.ClientUsage);
        using var authority = new PinnedAuthority([X509CertificateLoader.LoadCertificate(ours.RawData)]);
        var trusts = RedisBackplane.TrustOnly(authority);

        // The system knows no such authority, so the chain it built is in error: the pinned one decides.
        Assert.True(trusts(this, server, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.True(trusts(this, server, null, SslPolicyErrors.None));

        // Another authority of the same name, a certificate for clients, another host's name and no certificate.
        Assert.False(trusts(this, stranger, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(trusts(this, client, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(trusts(this, server, null, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch));
        Assert.False(trusts(this, null, null, SslPolicyErrors.RemoteCertificateNotAvailable));
    }

    [Theory]
    [InlineData("valkey.internal:6380,ssl=true", true, true)]
    [InlineData("valkey.internal:6380", true, false)]
    [InlineData("valkey.internal:6380,ssl=true", false, false)]
    public void An_authority_of_the_backplane_needs_tls_and_its_file(string connection, bool exists, bool valid)
    {
        var folder = Directory.CreateTempSubdirectory("odc-backplane-");
        try
        {
            var path = Path.Combine(folder.FullName, "ca.crt");
            if (exists)
            {
                using var authority = Authority("Stack");
                File.WriteAllText(path, authority.ExportCertificatePem());
            }

            var options = new RealtimeOptions { Redis = { ConnectionString = connection, CertificateAuthorityPath = path } };
            var result = new RealtimeSettings(new HostingEnvironment { EnvironmentName = "Production" }, Options.Create(new OrganizationOptions())).Validate(null, options);

            Assert.Equal(valid, result.Succeeded);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_live_connection_is_refused_with_503_while_the_backplane_is_away_and_logged_once_a_minute()
    {
        var logger = new RecordingLogger<LiveBackplaneMiddleware>();
        var throttle = new LogThrottle(new FakeTimeProvider());
        var connection = new FakeConnection();

        foreach (var failure in (Exception?[])[null, new InvalidOperationException("password=" + Secret), new TimeoutException()])
        {
            connection.Failure = failure;
            var refused = await SendAsync("/api/v1/live/negotiate", throttle, logger, connection);

            Assert.Equal((StatusCodes.Status503ServiceUnavailable, "10"), (refused.Response.StatusCode, refused.Response.Headers.RetryAfter.ToString()));
            refused.Response.Body.Position = 0;
            using var body = await JsonDocument.ParseAsync(refused.Response.Body, default, TestContext.Current.CancellationToken);
            Assert.Equal("realtime_unavailable", body.RootElement.GetProperty("code").GetString());
        }

        Assert.Single(logger.Messages);
        connection.Failure = null;
        Assert.Equal(StatusCodes.Status200OK, (await SendAsync("/api/v1/documents", throttle, logger, connection)).Response.StatusCode);

        connection.Connected = true;
        Assert.Equal(StatusCodes.Status200OK, (await SendAsync("/API/v1/live/negotiate", throttle, logger, connection)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status200OK, (await SendAsync("/api/v1/live/negotiate", throttle, logger, connection: null)).Response.StatusCode);
    }

    /// <summary>
    /// Makes an authority.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>The certificate with its key.</returns>
    private static X509Certificate2 Authority(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    /// <summary>
    /// Issues a certificate.
    /// </summary>
    /// <param name="authority">Who issues it.</param>
    /// <param name="name">Its name.</param>
    /// <param name="usage">What it is for.</param>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 Issue(X509Certificate2 authority, string name, string usage)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
        return request.Create(authority, DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(7), RandomNumberGenerator.GetBytes(16));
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
    /// <param name="organizations">The number of processes; one when left out.</param>
    /// <returns>The result.</returns>
    private static ValidateOptionsResult Validate(string environment, string? connection, string prefix, OrganizationOptions? organizations = null)
        => new RealtimeSettings(new HostingEnvironment { EnvironmentName = environment }, Options.Create(organizations ?? new OrganizationOptions()))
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
    /// Sends a request through the middleware.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="throttle">The throttle of the log.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="connection">The backplane's connection, or null without a backplane.</param>
    /// <returns>The request, answered.</returns>
    private static async Task<DefaultHttpContext> SendAsync(string path, LogThrottle throttle, RecordingLogger<LiveBackplaneMiddleware> logger, FakeConnection? connection)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider(),
        };
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        await new LiveBackplaneMiddleware(static _ => Task.CompletedTask, throttle, logger, connection).InvokeAsync(context);
        return context;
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
}

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Realtime;
using ODC.Web.Realtime;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The host of a worker (<c>Hosting:Role=Worker</c>): it answers its health and nothing else, holds no signing key of the
/// tokens and sends live messages through the backplane of the web processes.
/// </summary>
public sealed class WorkerHostTests
{
    [Fact]
    public async Task A_worker_answers_only_its_health()
    {
        await using var worker = Pipeline(ProcessRole.Worker);

        Assert.Equal(["/health/live", "/health/ready"], worker.Endpoints().Select(static e => e.RoutePattern.RawText).Order(StringComparer.Ordinal));
        Assert.Empty(await worker.App.Services.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync());
    }

    [Fact]
    public async Task A_worker_runs_without_the_signing_key_of_the_tokens()
    {
        await using var worker = Pipeline(ProcessRole.Worker);

        // Neither the background services nor the sending of live messages ask for the key; whoever does is refused, so none is
        // ever made in App_Data/keys.
        Assert.NotEmpty(worker.App.Services.GetServices<IHostedService>());
        Assert.IsType<LiveMessages>(worker.App.Services.GetRequiredService<ILiveMessages>());
        Assert.Throws<InvalidOperationException>(() => worker.App.Services.GetRequiredService<JwtSigningKey>());
    }

    [Fact]
    public async Task Each_role_checks_what_it_works_with()
    {
        await using var all = Pipeline(ProcessRole.All);
        await using var web = Pipeline(ProcessRole.Web);
        await using var auth = Pipeline(ProcessRole.Auth);
        await using var worker = Pipeline(ProcessRole.Worker);

        Assert.Equal(["antivirus", "auth-server", "backups", "databases", "documents-destruction", "documents-evidence", "documents-long-term-copies", "sign-in-certificates", "signing", "storage"], Checks(web));
        Assert.Equal(["backups", "databases", "documents-destruction", "documents-evidence", "documents-long-term-copies", "jwt-key", "sign-in-certificates"], Checks(auth));
        Assert.Equal(["backups", "databases", "documents-destruction", "documents-evidence", "documents-integrity", "documents-long-term-copies", "jobs", "sign-in-certificates", "storage", "telegram-token"], Checks(worker));

        // A process that does everything has no authentication server to ask.
        Assert.Equal(Checks(web).Union(Checks(auth), StringComparer.Ordinal).Union(Checks(worker), StringComparer.Ordinal).Except(["auth-server"], StringComparer.Ordinal).Order(StringComparer.Ordinal), Checks(all));
    }

    [Theory]
    [InlineData(ProcessRole.Web)]
    [InlineData(ProcessRole.Auth)]
    [InlineData(ProcessRole.Worker)]
    public async Task Every_process_of_a_split_cabinet_uses_the_backplane(ProcessRole role)
    {
        await using var pipeline = Pipeline(role, "localhost:6379");

        // Not resolved: the manager connects as it is created.
        var manager = pipeline.Registrations.Last(static d => d.ServiceType == typeof(HubLifetimeManager<>));

        Assert.Equal(typeof(RedisHubLifetimeManager<>), manager.ImplementationType);
        Assert.Contains("live-backplane", Checks(pipeline));
    }

    /// <summary>
    /// Builds the host with a role.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="redis">The backplane; none when left out.</param>
    /// <returns>The host; the caller disposes of it.</returns>
    private static RealPipeline Pipeline(ProcessRole role, string? redis = null)
        => new(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [ProcessRoles.SettingKey] = role.ToString(),
            [RealtimeOptions.RedisConnectionStringKey] = redis,
        });

    /// <summary>
    /// Lists the readiness checks of a host.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <returns>Their names in order.</returns>
    private static List<string> Checks(RealPipeline pipeline)
        => [.. pipeline.App.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Select(static r => r.Name).Order(StringComparer.Ordinal)];
}

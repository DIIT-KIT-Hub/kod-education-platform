using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The readiness check on the master test database: healthy with nothing failed, degraded while the outbox holds dead
/// messages and — review R4-W02 — while an e-mail died recently, until the operator brings it back or discards it or —
/// review R4-Y05 — a day has passed since it died (it stays listed for the operator).
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DatabaseHealthCheckTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Dead_e_mails_make_the_cabinet_degraded_until_none_is_left()
    {
        database.Reset();
        await RequireCurrentServerAsync();
        await using var services = Services();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var outbox = new OutboxStatus();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var keys = Keys(clock);
        var check = Check(services, registry, outbox, keys, clock);
        var now = clock.GetUtcNow();

        // A waiting e-mail is no failure.
        await using (var scope = services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.OutboxEmails.Add(new OutboxEmail([1], now));
            await master.SaveChangesAsync(Token);
        }

        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);

        // One refused for good, one dead after every attempt.
        await AddDeadAsync(services, now);
        await using (var scope = services.CreateAsyncScope())
        {
            Assert.Equal(2, await EmailAdministration.CountDeadAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), Token));
        }

        var degraded = await check.CheckHealthAsync(new HealthCheckContext(), Token);
        Assert.Equal((HealthStatus.Degraded, "2 e-mails died within the last day."), (degraded.Status, degraded.Description));

        // Dead outbox messages are named first; once both are gone the cabinet is healthy again.
        outbox.Record(0, 1);
        Assert.Equal("1 outbox messages are dead.", (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Description);
        outbox.Record(0, 0);
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<MasterDbContext>().OutboxEmails.Where(static e => e.FailedAt != null).ExecuteDeleteAsync(Token);
        }

        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);
    }

    [Fact]
    public async Task Events_that_could_not_be_written_make_the_cabinet_degraded_for_a_day()
    {
        database.Reset();
        await RequireCurrentServerAsync();
        await using var services = Services();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var outbox = new OutboxStatus();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var keys = Keys(clock);
        var check = Check(services, registry, outbox, keys, clock);

        outbox.RecordLost(clock.GetUtcNow(), 2);
        var degraded = await check.CheckHealthAsync(new HealthCheckContext(), Token);
        Assert.Equal((HealthStatus.Degraded, "2 integration events were lost within the last day."), (degraded.Status, degraded.Description));

        clock.Advance(OutboxStatus.AlertWindow);
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);
    }

    [Fact]
    public async Task A_dead_e_mail_makes_the_cabinet_degraded_only_for_a_day_after_it_died()
    {
        // Review R4-Y05: one mistyped address kept the readiness check degraded for the 30 days a dead e-mail is kept, so
        // a monitor learned to ignore it. Now it is degraded for a day after the death; the operator still lists it.
        database.Reset();
        await RequireCurrentServerAsync();
        await using var services = Services();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var keys = Keys(clock);
        var check = Check(services, registry, new OutboxStatus(), keys, clock);
        await AddDeadAsync(services, clock.GetUtcNow());

        clock.Advance(EmailAdministration.AlertWindow - TimeSpan.FromMinutes(1));
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);

        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);
        await using (var scope = services.CreateAsyncScope())
        {
            Assert.Equal(2, await EmailAdministration.CountDeadAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), Token));
        }

        // Another death counts anew.
        await AddDeadAsync(services, clock.GetUtcNow());
        Assert.Equal("2 e-mails died within the last day.", (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Description);
        Assert.Equal(TimeSpan.FromDays(1), EmailAdministration.AlertWindow);
    }

    [Fact]
    public async Task A_server_older_than_the_operators_minimum_makes_the_cabinet_degraded()
    {
        // Audit finding DB-03: the operator's setting raises the minimum of the server's own major release.
        database.Reset();
        await using var services = Services();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        using var keys = Keys(TimeProvider.System);
        var version = await ServerVersionAsync();
        var minimum = string.Create(CultureInfo.InvariantCulture, $"{version.Major}.{version.Minor + 100}");

        var result = await Check(services, registry, new OutboxStatus(), keys, TimeProvider.System, minimum).CheckHealthAsync(new HealthCheckContext(), Token);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains($"older than {minimum}", result.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_trail_not_verified_whole_for_two_intervals_makes_the_cabinet_degraded()
    {
        // Review R5-C07: a whole verification that never came to its end was only a line of the log.
        database.Reset();
        await RequireCurrentServerAsync();
        await using var services = Services();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        using var registry = new OrganizationRegistry(scopes, TimeProvider.System);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var keys = Keys(clock);
        var interval = TimeSpan.FromHours(6);

        // Nothing answers at the address of the trail's database, so no verification comes to its end.
        var unreachable = new MasterDatabase("Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=2", new DatabaseOptions { SeparateRole = false });
        var trails = new AuditTrails(scopes, unreachable, registry, null!, new OrganizationSchema(), keys, null!, clock, NullLogger<AuditTrails>.Instance);
        var check = Check(services, registry, new OutboxStatus(), keys, clock, trails: trails);

        await trails.VerifyDueAsync(interval, Token);
        clock.Advance(interval + interval);
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);

        clock.Advance(TimeSpan.FromMinutes(1));
        var degraded = await check.CheckHealthAsync(new HealthCheckContext(), Token);
        Assert.Equal((HealthStatus.Degraded, "1 audit trails were not verified whole in time."), (degraded.Status, degraded.Description));
    }

    /// <summary>
    /// The key of the chains, given instead of the master's secret.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <returns>The keys.</returns>
    private static AuditChainKeys Keys(TimeProvider clock)
    {
        var keys = new AuditChainKeys(null!, null!, null!, clock, NullLogger<AuditChainKeys>.Instance);
        keys.Use(new AuditChainKey(RandomNumberGenerator.GetBytes(32)));
        return keys;
    }

    /// <summary>
    /// The readiness check.
    /// </summary>
    /// <param name="services">The services of the master database.</param>
    /// <param name="registry">The registry.</param>
    /// <param name="outbox">The outbox counts.</param>
    /// <param name="keys">The key of the chains.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="minimum">The oldest server release the operator trusts, if set.</param>
    /// <param name="trails">The chains of the audit trails (none: some that no background work verified).</param>
    /// <returns>The check.</returns>
    private static DatabaseHealthCheck Check(ServiceProvider services, OrganizationRegistry registry, OutboxStatus outbox, AuditChainKeys keys, TimeProvider clock, string? minimum = null, AuditTrails? trails = null)
    {
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        trails ??= new AuditTrails(scopes, null!, registry, null!, new OrganizationSchema(), keys, null!, clock, NullLogger<AuditTrails>.Instance);
        return new DatabaseHealthCheck(scopes, registry, new OrganizationSchema(), outbox, trails, Options.Create(new DatabaseOptions { MinimumServerVersion = minimum }), clock);
    }

    /// <summary>
    /// Adds two dead e-mails: one refused for good, one dead after every attempt.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="at">When they died.</param>
    /// <returns>A task.</returns>
    private static async Task AddDeadAsync(ServiceProvider services, DateTimeOffset at)
    {
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var refused = new OutboxEmail([2], at);
        refused.Refused(at, "SmtpCommandException 550 5.1.1");
        var failed = new OutboxEmail([3], at);
        for (var attempt = 0; attempt < OutboxEmail.MaxAttempts; attempt++)
        {
            failed.Failed(at, "SocketException");
        }

        master.OutboxEmails.AddRange(refused, failed);
        await master.SaveChangesAsync(Token);
    }

    /// <summary>
    /// The version of the test server.
    /// </summary>
    /// <returns>The version.</returns>
    private async Task<Version> ServerVersionAsync()
    {
        await using var master = new MasterDbContext(database.MasterOptions);
        await master.Database.OpenConnectionAsync(Token);
        return ((NpgsqlConnection)master.Database.GetDbConnection()).PostgreSqlVersion;
    }

    /// <summary>
    /// Skips a test that expects a healthy cabinet on a server without the known security fixes (which degrades it).
    /// </summary>
    /// <returns>A task.</returns>
    private async Task RequireCurrentServerAsync()
        => Required.SkipWhen(PostgresReleases.WarningOf("PostgreSQL server", await ServerVersionAsync(), null) is not null, "The PostgreSQL server of the tests lacks the known security fixes, which makes the cabinet degraded: update it.");

    /// <summary>
    /// The services of the master test database.
    /// </summary>
    /// <returns>The services.</returns>
    private ServiceProvider Services() => new ServiceCollection()
        .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
        .BuildServiceProvider();
}

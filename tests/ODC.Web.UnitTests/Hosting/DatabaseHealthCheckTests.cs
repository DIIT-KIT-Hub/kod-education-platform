using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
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
        await using var services = Services();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var outbox = new OutboxStatus();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var check = new DatabaseHealthCheck(services.GetRequiredService<IServiceScopeFactory>(), registry, new OrganizationSchema(), outbox, clock);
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
    public async Task A_dead_e_mail_makes_the_cabinet_degraded_only_for_a_day_after_it_died()
    {
        // Review R4-Y05: one mistyped address kept the readiness check degraded for the 30 days a dead e-mail is kept, so
        // a monitor learned to ignore it. Now it is degraded for a day after the death; the operator still lists it.
        database.Reset();
        await using var services = Services();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var check = new DatabaseHealthCheck(services.GetRequiredService<IServiceScopeFactory>(), registry, new OrganizationSchema(), new OutboxStatus(), clock);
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
    /// The services of the master test database.
    /// </summary>
    /// <returns>The services.</returns>
    private ServiceProvider Services() => new ServiceCollection()
        .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
        .BuildServiceProvider();
}

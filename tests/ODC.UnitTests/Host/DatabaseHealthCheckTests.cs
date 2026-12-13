using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Web.Hosting;

namespace ODC.UnitTests.Host;

/// <summary>
/// The readiness check on the master test database: healthy with nothing failed, degraded while the outbox holds dead
/// messages and — review R4-W02 — while the e-mail queue holds dead e-mails, until the operator brings them back or
/// discards them.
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
        await using var services = new ServiceCollection()
            .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
            .BuildServiceProvider();
        using var registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var outbox = new OutboxStatus();
        var check = new DatabaseHealthCheck(services.GetRequiredService<IServiceScopeFactory>(), registry, new OrganizationSchema(), outbox);
        var now = DateTimeOffset.UtcNow;

        // A waiting e-mail is no failure.
        await using (var scope = services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.OutboxEmails.Add(new OutboxEmail([1], now));
            await master.SaveChangesAsync(Token);
        }

        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);

        // One refused for good, one dead after every attempt.
        await using (var scope = services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var refused = new OutboxEmail([2], now);
            refused.Refused(now, "SmtpCommandException 550 5.1.1");
            var failed = new OutboxEmail([3], now);
            for (var attempt = 0; attempt < OutboxEmail.MaxAttempts; attempt++)
            {
                failed.Failed(now, "SocketException");
            }

            master.OutboxEmails.AddRange(refused, failed);
            await master.SaveChangesAsync(Token);
            Assert.Equal(2, await EmailAdministration.CountDeadAsync(master, Token));
        }

        var degraded = await check.CheckHealthAsync(new HealthCheckContext(), Token);
        Assert.Equal((HealthStatus.Degraded, "2 e-mails are dead."), (degraded.Status, degraded.Description));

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
}

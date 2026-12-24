using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The readiness of the daily backups: only the schedule's own count, and only while it is on.
/// </summary>
/// <param name="database">The databases.</param>
public sealed class BackupHealthCheckTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [Theory]
    [InlineData(false, null, 0, HealthStatus.Healthy)]
    [InlineData(true, null, 0, HealthStatus.Degraded)]
    [InlineData(true, BackupTrigger.Operator, 1, HealthStatus.Degraded)]
    [InlineData(true, BackupTrigger.Scheduled, 1, HealthStatus.Healthy)]
    [InlineData(true, BackupTrigger.Scheduled, 37, HealthStatus.Degraded)]
    public async Task A_schedule_without_a_fresh_backup_makes_the_cabinet_degraded(bool enabled, BackupTrigger? made, int hoursAgo, HealthStatus expected)
    {
        var token = TestContext.Current.CancellationToken;
        database.Reset();
        if (made is { } trigger)
        {
            var at = DateTimeOffset.UtcNow.AddHours(-hoursAgo);
            var run = new BackupRun(null, "platform", trigger, null, at);
            run.Succeed("platform-1", 1, at, null, at);
            await using var master = new MasterDbContext(database.MasterOptions);
            master.BackupRuns.Add(run);
            await master.SaveChangesAsync(token);
        }

        var options = Options.Create(new BackupOptions { Schedule = new BackupScheduleOptions { Enabled = enabled } });
        await using var services = new ServiceCollection()
            .AddDbContext<MasterDbContext>(builder => database.UseMaster(builder))
            .AddSingleton(TimeProvider.System)
            .AddSingleton(options)
            .AddScoped<BackupStatusReader>()
            .BuildServiceProvider();
        var check = new BackupHealthCheck(services.GetRequiredService<IServiceScopeFactory>(), options);

        Assert.Equal(expected, (await check.CheckHealthAsync(new HealthCheckContext(), token)).Status);
    }
}

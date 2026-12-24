using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Web.Hosting;

/// <summary>
/// The daily backups (<c>/health/ready</c>, only while <c>Organizations:Backups:Schedule:Enabled</c>): degraded while the
/// newest scheduled backup of the platform or of an active organization failed, or a good one is older than
/// <c>Organizations:Backups:WarnAfterHours</c>. Backups made by hand do not count: a schedule that stopped is to be repaired
/// even so.
/// </summary>
/// <param name="scopes">Creates the scope of the records.</param>
/// <param name="options">The settings of the backups.</param>
internal sealed class BackupHealthCheck(IServiceScopeFactory scopes, IOptions<BackupOptions> options) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!options.Value.Schedule.Enabled)
        {
            return HealthCheckResult.Healthy();
        }

        await using var scope = scopes.CreateAsyncScope();
        var statuses = await scope.ServiceProvider.GetRequiredService<BackupStatusReader>().ReadAllAsync(BackupTrigger.Scheduled, cancellationToken);
        var codes = string.Join(", ", statuses.Where(static s => s.NeedsAttention).Select(static s => s.Target.Code));
        return codes.Length == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded($"The scheduled backups failed, are too old or have a problem: {codes}.");
    }
}

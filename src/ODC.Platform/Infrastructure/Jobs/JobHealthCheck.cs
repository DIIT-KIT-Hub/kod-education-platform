using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Degrades the readiness of a worker while a job it knows of has waited too long: its workers are all busy with long ones,
/// or stand still. It reads the memory of the process alone.
/// </summary>
/// <param name="schedule">The expected jobs.</param>
internal sealed class JobHealthCheck(JobSchedule schedule) : IHealthCheck
{
    /// <summary>
    /// How long a due job may wait.
    /// </summary>
    private static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(15);

    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(schedule.FindDelay() > LongestDelay
            ? HealthCheckResult.Degraded("An export or an import has been waiting for a worker for more than 15 minutes.")
            : HealthCheckResult.Healthy());
}

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Web.Logging;

/// <summary>
/// The readiness of the log: degraded for a quarter of an hour after a sink failed to write
/// (<see cref="LogSinkReports"/>), healthy again once that long passed without a failure. The health checks' own
/// warning of a degraded check goes to every sink, the <c>logs</c> table too, and that is kept on purpose: a sink that
/// still fails reports again and keeps the log degraded, as it should, while one that writes again reports nothing (its
/// account of the rows it removed is no failure), so the state ends a quarter of an hour after the last real failure.
/// </summary>
/// <param name="time">The clock.</param>
/// <param name="reports">The reports of the sinks.</param>
internal sealed class LogSinkHealth(TimeProvider time, LogSinkReports reports) : IHealthCheck
{
    /// <summary>
    /// How long a failure keeps the readiness degraded.
    /// </summary>
    public static readonly TimeSpan AlertWindow = TimeSpan.FromMinutes(15);

    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var result = reports.LastFailure is { } last && time.GetUtcNow() - last < AlertWindow
            ? HealthCheckResult.Degraded("The log could not be written within the last 15 minutes.")
            : HealthCheckResult.Healthy();
        return Task.FromResult(result);
    }
}

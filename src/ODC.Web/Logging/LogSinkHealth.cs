using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Telemetry;
using Serilog.Debugging;

namespace ODC.Web.Logging;

/// <summary>
/// What Serilog's sinks report about themselves (<see cref="SelfLog"/>): a log that cannot be written — the database of
/// the log down, a full disk, a collector that refuses — would otherwise fail in silence, exactly when its lines are
/// needed. Every report goes to the error stream (the service manager's journal keeps it), counts in the metric
/// <c>odc.log.failures</c> and makes <c>/health/ready</c> degraded for a quarter of an hour.
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class LogSinkHealth(TimeProvider time) : IHealthCheck
{
    /// <summary>
    /// How long a failure keeps the readiness degraded.
    /// </summary>
    public static readonly TimeSpan AlertWindow = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The moment of the last report, in ticks of UTC (0: none).
    /// </summary>
    private static long _lastFailure;

    /// <summary>
    /// The metrics of the cabinet, once the services are built.
    /// </summary>
    private static OdcMetrics? _metrics;

    /// <summary>
    /// Gets the moment of the last report, if any.
    /// </summary>
    public static DateTimeOffset? LastFailure
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastFailure);
            return ticks > 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;
        }
    }

    /// <summary>
    /// Starts listening to the sinks' reports.
    /// </summary>
    /// <param name="metrics">The metrics of the cabinet.</param>
    public static void Listen(OdcMetrics? metrics)
    {
        _metrics = metrics;
        SelfLog.Enable(static message => Report(message, TimeProvider.System.GetUtcNow()));
    }

    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var result = LastFailure is { } last && time.GetUtcNow() - last < AlertWindow
            ? HealthCheckResult.Degraded("The log could not be written within the last 15 minutes.")
            : HealthCheckResult.Healthy();
        return Task.FromResult(result);
    }

    /// <summary>
    /// Records a report of a sink.
    /// </summary>
    /// <param name="message">The report.</param>
    /// <param name="now">The moment.</param>
    internal static void Report(string message, DateTimeOffset now)
    {
        Interlocked.Exchange(ref _lastFailure, now.UtcTicks);
        _metrics?.RecordLogFailure();
        Console.Error.WriteLine(message);
    }
}

using System.Text.RegularExpressions;
using ODC.Platform.Infrastructure.Telemetry;
using Serilog.Debugging;

namespace ODC.Web.Logging;

/// <summary>
/// What Serilog's sinks report about themselves (<see cref="SelfLog"/>): a log that cannot be written — the database of
/// the log down, a full disk, a collector that refuses — would otherwise fail in silence, exactly when its lines are
/// needed. Every report is a failure: it goes to the error stream (the service manager's journal keeps it), counts in
/// the metric <c>odc.log.failures</c> and makes <c>/health/ready</c> degraded (<see cref="LogSinkHealth"/>). The one
/// exception is the report of a success: the PostgreSQL sink (Serilog.Sinks.Postgresql.Alternative 4.4.0, whose API
/// tells nothing apart) writes after each batch, once it removed the rows past their retention, "Deleted N log entries
/// older than …" to the same <see cref="SelfLog"/>. That line, and only that line in the very form the sink writes it, is
/// no failure; anything else — a line of another form, a line of several lines — still is, so no failure is ever lost
/// for looking like one.
/// </summary>
/// <param name="errors">Where a failure is written; <see langword="null"/>: the process's error stream.</param>
internal sealed partial class LogSinkReports(TextWriter? errors = null)
{
    /// <summary>
    /// The moment of the last failure, in ticks of UTC (0: none).
    /// </summary>
    private long _lastFailure;

    /// <summary>
    /// The metrics of the cabinet, once the services are built.
    /// </summary>
    private volatile OdcMetrics? _metrics;

    /// <summary>
    /// Gets the reports of the process: <see cref="SelfLog"/> is one per process.
    /// </summary>
    public static LogSinkReports Shared { get; } = new();

    /// <summary>
    /// Gets the moment of the last failure, if any.
    /// </summary>
    public DateTimeOffset? LastFailure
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
    public void Listen(OdcMetrics? metrics)
    {
        Attach(metrics);
        SelfLog.Enable(message => Report(message, TimeProvider.System.GetUtcNow()));
    }

    /// <summary>
    /// Counts the failures in the metrics of a container.
    /// </summary>
    /// <param name="metrics">The metrics of the cabinet.</param>
    public void Attach(OdcMetrics? metrics) => _metrics = metrics;

    /// <summary>
    /// Records a report of a sink.
    /// </summary>
    /// <param name="message">The report, as <see cref="SelfLog"/> gives it: the moment in UTC, a space, the text.</param>
    /// <param name="now">The moment.</param>
    /// <returns>Whether the report was a failure.</returns>
    public bool Report(string message, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (IsSuccess(message))
        {
            return false;
        }

        Interlocked.Exchange(ref _lastFailure, now.UtcTicks);
        _metrics?.RecordLogFailure();
        (errors ?? Console.Error).WriteLine(message);
        return true;
    }

    /// <summary>
    /// Tells whether a report is the PostgreSQL sink's account of its retention, a success: <see cref="SelfLog"/>'s
    /// moment (<c>DateTime.ToString("o")</c> of UTC), then exactly the sink's sentence with a count and a moment on one
    /// line (the moment in the culture of the process).
    /// </summary>
    /// <param name="message">The report.</param>
    /// <returns>Whether it reports a success.</returns>
    internal static bool IsSuccess(string message) => RetentionDone().IsMatch(message);

    /// <summary>
    /// The sink's report of the rows it removed past their retention.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(
        @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?Z Deleted [0-9]{1,19} log entries older than [^\r\n]{1,64}\.\z",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex RetentionDone();
}

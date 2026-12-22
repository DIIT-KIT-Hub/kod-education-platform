using System.Diagnostics.Metrics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Web.Logging;

namespace ODC.Web.UnitTests.Logging;

/// <summary>
/// The health of the log's sinks: a report of a sink that failed to write makes the readiness degraded for a quarter of an
/// hour, counts in <c>odc.log.failures</c> and goes to the error stream, while the PostgreSQL sink's account of the rows it
/// removed past their retention — written to the same <c>SelfLog</c> after every batch — is no failure (it kept
/// <c>/health/ready</c> degraded for good: the degraded check's own warning went to the <c>logs</c> table, the next batch
/// reported its retention again, and so on).
/// </summary>
public sealed class LogSinkHealthTests : IDisposable
{
    /// <summary>
    /// The services that create the meter of the metrics.
    /// </summary>
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 17, 24, 50, TimeSpan.Zero));

    /// <summary>
    /// What the reports wrote to their error stream.
    /// </summary>
    private readonly StringWriter _errors = new(CultureInfo.InvariantCulture);

    /// <summary>
    /// The failures the metric counted.
    /// </summary>
    private long _counted;

    [Theory]
    [InlineData(0, "uk-UA")]
    [InlineData(125, "uk-UA")]
    [InlineData(125, "en-US")]
    [InlineData(4_000_000_000L, "")]
    public async Task The_sinks_account_of_its_retention_is_no_failure(long count, string culture)
    {
        var (reports, health, listener) = Watch();
        using (listener)
        {
            var report = AsTheSinkWritesIt(count, _time.GetUtcNow().AddDays(-90), CultureInfo.GetCultureInfo(culture));

            Assert.False(reports.Report(report, _time.GetUtcNow()));
            Assert.Null(reports.LastFailure);
            Assert.Equal(HealthStatus.Healthy, (await CheckAsync(health)).Status);
            Assert.Equal(0, Interlocked.Read(ref _counted));
            Assert.Empty(_errors.ToString());
        }
    }

    [Fact]
    public async Task A_failure_to_write_degrades_the_readiness_for_a_quarter_of_an_hour_and_counts()
    {
        var (reports, health, listener) = Watch();
        using (listener)
        {
            const string Failure = "2026-12-22T17:24:50.0397987Z Failed to emit a batch of 3 events: Npgsql.NpgsqlException (0x80004005): Failed to connect to 127.0.0.1:5432";
            Assert.True(reports.Report(Failure, _time.GetUtcNow()));

            var degraded = await CheckAsync(health);
            Assert.Equal(HealthStatus.Degraded, degraded.Status);
            Assert.Equal(1, Interlocked.Read(ref _counted));
            Assert.Contains("Failed to connect", _errors.ToString(), StringComparison.Ordinal);

            // The sink writing again says only that it removed old rows: the state ends on its own, a quarter of an hour
            // after the failure.
            _time.Advance(TimeSpan.FromMinutes(14));
            reports.Report(AsTheSinkWritesIt(0, _time.GetUtcNow().AddDays(-90), CultureInfo.GetCultureInfo("uk-UA")), _time.GetUtcNow());
            Assert.Equal(HealthStatus.Degraded, (await CheckAsync(health)).Status);
            _time.Advance(LogSinkHealth.AlertWindow - TimeSpan.FromMinutes(14));
            Assert.Equal(HealthStatus.Healthy, (await CheckAsync(health)).Status);
            Assert.Equal(1, Interlocked.Read(ref _counted));
        }
    }

    [Theory]
    [InlineData("2026-12-22T17:24:50.0397987Z Deleted 0 log entries older than 23.09.2026 17:24:50.\nNpgsql.PostgresException: 42501: permission denied for table logs")]
    [InlineData("2026-12-22T17:24:50.0397987Z Deleted 0 log entries older than 23.09.2026 17:24:50. Then it failed.\r\n")]
    [InlineData("2026-12-22T17:24:50.0397987Z Deleted some log entries older than 23.09.2026 17:24:50.")]
    [InlineData("2026-12-22T17:24:50.0397987Z Deleted -1 log entries older than 23.09.2026 17:24:50.")]
    [InlineData("2026-12-22T17:24:50.0397987Z Exception while deleting log entries older than 23.09.2026 17:24:50.")]
    [InlineData("2026-12-22T17:24:50.0397987Z Error: Deleted 0 log entries older than 23.09.2026 17:24:50.")]
    [InlineData("Deleted 0 log entries older than 23.09.2026 17:24:50.")]
    [InlineData("")]
    public async Task Anything_but_that_very_account_is_a_failure(string report)
    {
        var (reports, health, listener) = Watch();
        using (listener)
        {
            Assert.True(reports.Report(report, _time.GetUtcNow()));
            Assert.Equal(HealthStatus.Degraded, (await CheckAsync(health)).Status);
            Assert.Equal(1, Interlocked.Read(ref _counted));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _errors.Dispose();
        _services.Dispose();
    }

    /// <summary>
    /// The report the PostgreSQL sink gives <c>SelfLog</c> after removing the rows past their retention, as <c>SelfLog</c>
    /// hands it on: the moment in UTC, a space, the sentence with the cut-off in the culture of the process.
    /// </summary>
    /// <param name="count">The rows removed.</param>
    /// <param name="cutoff">The cut-off.</param>
    /// <param name="culture">The culture of the process.</param>
    /// <returns>The report.</returns>
    private static string AsTheSinkWritesIt(long count, DateTimeOffset cutoff, CultureInfo culture)
    {
        var sentence = string.Create(culture, $"Deleted {count} log entries older than {cutoff.UtcDateTime}.");
        return string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)} {sentence}");
    }

    /// <summary>
    /// Asks the health check.
    /// </summary>
    /// <param name="health">The check.</param>
    /// <returns>The result.</returns>
    private static Task<HealthCheckResult> CheckAsync(LogSinkHealth health)
        => health.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

    /// <summary>
    /// Reports of their own with the metrics of this test's container, the check reading them, and a listener counting
    /// <c>odc.log.failures</c> of this container alone.
    /// </summary>
    /// <returns>The reports, the check and the listener.</returns>
    private (LogSinkReports Reports, LogSinkHealth Health, MeterListener Listener) Watch()
    {
        var factory = _services.GetRequiredService<IMeterFactory>();
        var metrics = new OdcMetrics(factory);
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (ReferenceEquals(instrument.Meter.Scope, factory) && instrument.Name == "odc.log.failures")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref _counted, value));
        listener.Start();

        var reports = new LogSinkReports(_errors);
        reports.Attach(metrics);
        return (reports, new LogSinkHealth(_time, reports), listener);
    }
}

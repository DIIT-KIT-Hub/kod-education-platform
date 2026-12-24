using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ODC.Platform.Infrastructure.Telemetry;

/// <summary>
/// The cabinet's own metrics (meter <see cref="OdcTelemetry.Name"/>, created through <see cref="IMeterFactory"/> so every
/// container — a test's too — has its own): what the framework's meters (HTTP, Kestrel, the runtime, Npgsql, EF Core)
/// cannot tell. Names follow the OpenTelemetry conventions (lowercase, dotted, the <c>odc.</c> prefix, durations in
/// seconds, counters in the plural, no unit in the name), and every tag comes from a small bounded set — a request's or
/// an event's name, an outcome, an error code —, never a person, an organization, a path or a text (a series per value).
/// </summary>
public sealed class OdcMetrics
{
    /// <summary>
    /// The boundaries of the duration histograms, in seconds: from 5 ms (a read) to 30 s (an import, a signature check).
    /// </summary>
    private static readonly double[] DurationBuckets = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30];

    /// <summary>
    /// The duration of the commands and queries of the pipeline.
    /// </summary>
    private readonly Histogram<double> _requests;

    /// <summary>
    /// The deliveries of integration events by their outcome.
    /// </summary>
    private readonly Counter<long> _deliveries;

    /// <summary>
    /// The e-mails handed to the mail server.
    /// </summary>
    private readonly Counter<long> _emailsSent;

    /// <summary>
    /// The e-mails that cannot be sent and wait for the operator.
    /// </summary>
    private readonly Counter<long> _emailsDead;

    /// <summary>
    /// The attempts to deliver a webhook by their outcome.
    /// </summary>
    private readonly Counter<long> _webhooks;

    /// <summary>
    /// The audit entries written by the saves of the request.
    /// </summary>
    private readonly Counter<long> _auditEntries;

    /// <summary>
    /// The events the log could not write (Serilog's own diagnostics).
    /// </summary>
    private readonly Counter<long> _logFailures;

    /// <summary>
    /// The uploads given to the malware scanner by its answer.
    /// </summary>
    private readonly Counter<long> _filesScanned;

    /// <summary>
    /// Initializes a new instance of the <see cref="OdcMetrics"/> class.
    /// </summary>
    /// <param name="meterFactory">Creates the meter of the container.</param>
    public OdcMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        var meter = meterFactory.Create(OdcTelemetry.Name, OdcTelemetry.Version);
        _requests = meter.CreateHistogram(
            "odc.request.duration",
            unit: "s",
            description: "The duration of the commands and queries of the cabinet's pipeline.",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = DurationBuckets });
        _deliveries = meter.CreateCounter<long>("odc.outbox.deliveries", unit: "{delivery}", description: "The deliveries of integration events by their outcome.");
        _emailsSent = meter.CreateCounter<long>("odc.email.sent", unit: "{email}", description: "The e-mails the mail server accepted.");
        _emailsDead = meter.CreateCounter<long>("odc.email.dead", unit: "{email}", description: "The e-mails that cannot be sent and wait for the operator.");
        _webhooks = meter.CreateCounter<long>("odc.webhook.deliveries", unit: "{delivery}", description: "The attempts to deliver a webhook by their outcome.");
        _auditEntries = meter.CreateCounter<long>("odc.audit.entries", unit: "{entry}", description: "The audit entries written, by trail.");
        _logFailures = meter.CreateCounter<long>("odc.log.failures", unit: "{failure}", description: "The failures of the log's own sinks (a database or a collector that does not answer).");
        _filesScanned = meter.CreateCounter<long>("odc.files.scanned", unit: "{file}", description: "The uploads given to the malware scanner by its answer.");
    }

    /// <summary>
    /// Records a command or a query of the pipeline.
    /// </summary>
    /// <param name="request">The request's name.</param>
    /// <param name="kind"><c>command</c> or <c>query</c>.</param>
    /// <param name="outcome"><c>success</c>, <c>failure</c> or <c>exception</c>.</param>
    /// <param name="errorType">The error code or the exception's type, or null.</param>
    /// <param name="elapsed">How long it took.</param>
    public void RecordRequest(string request, string kind, string outcome, string? errorType, TimeSpan elapsed)
    {
        var tags = new TagList
        {
            { OdcTelemetry.RequestName, request },
            { OdcTelemetry.RequestKind, kind },
            { OdcTelemetry.Outcome, outcome },
        };
        if (errorType is not null)
        {
            tags.Add(OdcTelemetry.ErrorType, errorType);
        }

        _requests.Record(elapsed.TotalSeconds, tags);
    }

    /// <summary>
    /// Records the delivery of an integration event.
    /// </summary>
    /// <param name="eventType">The event's stable name.</param>
    /// <param name="outcome"><c>processed</c>, <c>retried</c> or <c>dead</c>.</param>
    public void RecordDelivery(string eventType, string outcome)
        => _deliveries.Add(1, new KeyValuePair<string, object?>("messaging.destination.name", eventType), new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));

    /// <summary>
    /// Records e-mails the mail server accepted.
    /// </summary>
    /// <param name="count">How many.</param>
    public void RecordEmailsSent(int count)
    {
        if (count > 0)
        {
            _emailsSent.Add(count);
        }
    }

    /// <summary>
    /// Records an e-mail that cannot be sent.
    /// </summary>
    public void RecordEmailDead() => _emailsDead.Add(1);

    /// <summary>
    /// Records an attempt to deliver a webhook.
    /// </summary>
    /// <param name="outcome"><c>delivered</c>, <c>retried</c> or <c>dead</c>.</param>
    public void RecordWebhook(string outcome) => _webhooks.Add(1, new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));

    /// <summary>
    /// Records audit entries written to a trail.
    /// </summary>
    /// <param name="trail"><c>platform</c> or <c>organization</c>.</param>
    /// <param name="count">How many.</param>
    public void RecordAuditEntries(string trail, int count)
    {
        if (count > 0)
        {
            _auditEntries.Add(count, new KeyValuePair<string, object?>("odc.audit.trail", trail));
        }
    }

    /// <summary>
    /// Records a failure of the log's own sinks.
    /// </summary>
    public void RecordLogFailure() => _logFailures.Add(1);

    /// <summary>
    /// Records an upload given to the malware scanner.
    /// </summary>
    /// <param name="outcome"><c>clean</c>, <c>infected</c> or <c>unavailable</c>.</param>
    public void RecordScan(string outcome) => _filesScanned.Add(1, new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));
}

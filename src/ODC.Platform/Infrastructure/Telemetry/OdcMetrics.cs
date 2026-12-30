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
    /// The integration events that could not be written to the outbox.
    /// </summary>
    private readonly Counter<long> _eventsLost;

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
    /// The scans given to the recognition of words by what became of them.
    /// </summary>
    private readonly Counter<long> _filesRecognized;

    /// <summary>
    /// The files read for the proposals of a card by the source of the text and what became of them.
    /// </summary>
    private readonly Counter<long> _captureReadings;

    /// <summary>
    /// The stored files no row named that a cleanup deleted.
    /// </summary>
    private readonly Counter<long> _filesOrphaned;

    /// <summary>
    /// The messages given to the broker by their kind and outcome.
    /// </summary>
    private readonly Counter<long> _brokerPublished;

    /// <summary>
    /// The pointers taken from the broker by what became of them.
    /// </summary>
    private readonly Counter<long> _brokerConsumed;

    /// <summary>
    /// The signals of other processes by their name.
    /// </summary>
    private readonly Counter<long> _brokerSignals;

    /// <summary>
    /// The requests refused because of a maintenance by its mode.
    /// </summary>
    private readonly Counter<long> _maintenanceRefusals;

    /// <summary>
    /// The exports and imports done in the background, by direction and outcome.
    /// </summary>
    private readonly Counter<long> _jobs;

    /// <summary>
    /// The files the cabinet made by their format and what became of them.
    /// </summary>
    private readonly Counter<long> _reports;

    /// <summary>
    /// The meter, for the instrument created only once somebody can answer it.
    /// </summary>
    private readonly Meter _meter;

    /// <summary>
    /// Guards <see cref="_maintenancePhase"/>.
    /// </summary>
    private readonly Lock _observing = new();

    /// <summary>
    /// Where the cabinet stands in a maintenance; nothing until <see cref="ObserveMaintenancePhase"/>.
    /// </summary>
    private ObservableGauge<int>? _maintenancePhase;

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
        _eventsLost = meter.CreateCounter<long>("odc.outbox.lost", unit: "{event}", description: "The integration events of a saved change that could not be written to the outbox.");
        _emailsSent = meter.CreateCounter<long>("odc.email.sent", unit: "{email}", description: "The e-mails the mail server accepted.");
        _emailsDead = meter.CreateCounter<long>("odc.email.dead", unit: "{email}", description: "The e-mails that cannot be sent and wait for the operator.");
        _webhooks = meter.CreateCounter<long>("odc.webhook.deliveries", unit: "{delivery}", description: "The attempts to deliver a webhook by their outcome.");
        _auditEntries = meter.CreateCounter<long>("odc.audit.entries", unit: "{entry}", description: "The audit entries written, by trail.");
        _logFailures = meter.CreateCounter<long>("odc.log.failures", unit: "{failure}", description: "The failures of the log's own sinks (a database or a collector that does not answer).");
        _filesScanned = meter.CreateCounter<long>("odc.files.scanned", unit: "{file}", description: "The uploads given to the malware scanner by its answer.");
        _filesRecognized = meter.CreateCounter<long>("odc.files.recognized", unit: "{file}", description: "The scans given to the recognition of words by what became of them.");
        _captureReadings = meter.CreateCounter<long>("odc.capture.readings", unit: "{file}", description: "The files read for the proposals of a document's card, by the source of the text and what became of them.");
        _filesOrphaned = meter.CreateCounter<long>("odc.files.orphans", unit: "{file}", description: "The stored files no row named that a cleanup deleted, by their kind.");
        _brokerPublished = meter.CreateCounter<long>("odc.broker.published", unit: "{message}", description: "The messages given to the broker by their kind and outcome.");
        _brokerConsumed = meter.CreateCounter<long>("odc.broker.consumed", unit: "{message}", description: "The pointers to the outbox taken from the broker by what became of them.");
        _brokerSignals = meter.CreateCounter<long>("odc.broker.signals", unit: "{signal}", description: "The signals received from other processes by their name.");
        _maintenanceRefusals = meter.CreateCounter<long>("odc.maintenance.refusals", unit: "{request}", description: "The requests refused because of a maintenance of the cabinet, by its mode.");
        _reports = meter.CreateCounter<long>("odc.reports.written", unit: "{file}", description: "The files the cabinet made of its lists and sheets, by their format and outcome.");
        _jobs = meter.CreateCounter<long>("odc.jobs.finished", unit: "{job}", description: "The exports and imports done in the background, by direction and what became of them.");
        _meter = meter;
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
    /// Records an integration event that could not be written to the outbox.
    /// </summary>
    /// <param name="eventType">The event's stable name.</param>
    public void RecordEventLost(string eventType) => _eventsLost.Add(1, new KeyValuePair<string, object?>("messaging.destination.name", eventType));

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

    /// <summary>
    /// Records a scan given to the recognition of words.
    /// </summary>
    /// <param name="outcome"><c>recognized</c>, <c>empty</c>, <c>refused</c>, <c>busy</c> or <c>unavailable</c>.</param>
    public void RecordRecognition(string outcome) => _filesRecognized.Add(1, new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));

    /// <summary>
    /// Records a file read for the proposals of a card; never whose it is or what it holds.
    /// </summary>
    /// <param name="source">Where the text comes from.</param>
    /// <param name="state">What became of the reading.</param>
    public void RecordCapture(string source, string state)
        => _captureReadings.Add(1, new KeyValuePair<string, object?>("source", source), new KeyValuePair<string, object?>("state", state));

    /// <summary>
    /// Records stored files no row named that a cleanup deleted.
    /// </summary>
    /// <param name="kind">The storage category, one of the cabinet's own (<c>documents</c>, <c>chats</c>), or <c>media</c>.</param>
    /// <param name="count">How many.</param>
    public void RecordOrphans(string kind, int count)
    {
        if (count > 0)
        {
            _filesOrphaned.Add(count, new KeyValuePair<string, object?>("odc.file.kind", kind));
        }
    }

    /// <summary>
    /// Records a message given to the broker, or one that could not be.
    /// </summary>
    /// <param name="kind"><c>pointer</c> or <c>signal</c>.</param>
    /// <param name="outcome"><c>published</c>, <c>dropped</c> (never offered: not connected, too many waiting) or
    /// <c>failed</c> (the broker did not take it).</param>
    public void RecordBrokerPublished(string kind, string outcome)
        => _brokerPublished.Add(1, new KeyValuePair<string, object?>("odc.broker.message", kind), new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));

    /// <summary>
    /// Records a pointer taken from the broker.
    /// </summary>
    /// <param name="outcome">What became of it (<c>PointerOutcome</c> in lower case, or <c>unreadable</c>).</param>
    public void RecordBrokerConsumed(string outcome) => _brokerConsumed.Add(1, new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));

    /// <summary>
    /// Records a signal another process sent.
    /// </summary>
    /// <param name="name">One of the fixed names of the signals.</param>
    public void RecordSignalReceived(string name) => _brokerSignals.Add(1, new KeyValuePair<string, object?>("odc.broker.signal", name));

    /// <summary>
    /// Records a request refused because of a maintenance.
    /// </summary>
    /// <param name="mode"><c>read_only</c> or <c>full</c>.</param>
    public void RecordMaintenanceRefusal(string mode) => _maintenanceRefusals.Add(1, new KeyValuePair<string, object?>("odc.maintenance.mode", mode));

    /// <summary>
    /// Counts the end of an attempt of a job.
    /// </summary>
    /// <param name="direction">Whether a file was made or read.</param>
    /// <param name="outcome">What became of it: <c>succeeded</c>, <c>checked</c>, <c>failed</c>, <c>cancelled</c>, <c>retried</c>, <c>released</c> or <c>lost</c>.</param>
    public void RecordJob(string direction, string outcome)
        => _jobs.Add(1, new KeyValuePair<string, object?>("odc.job.direction", direction), new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));

    /// <summary>
    /// Records a file of a list or a sheet; never what it holds or who asked for it.
    /// </summary>
    /// <param name="format"><c>xlsx</c>, <c>csv</c> or <c>pdf</c>.</param>
    /// <param name="outcome"><c>written</c>, <c>busy</c> or <c>too_large</c>.</param>
    public void RecordReport(string format, string outcome)
        => _reports.Add(1, new KeyValuePair<string, object?>("odc.report.format", format), new KeyValuePair<string, object?>(OdcTelemetry.Outcome, outcome));

    /// <summary>
    /// Has the gauge <c>odc.maintenance.phase</c> tell where the cabinet stands. It is created by the first call; another one
    /// changes nothing.
    /// </summary>
    /// <param name="phase">Answers 0 (none), 1 (announced), 2 (read-only) or 3 (closed).</param>
    public void ObserveMaintenancePhase(Func<int> phase)
    {
        ArgumentNullException.ThrowIfNull(phase);
        lock (_observing)
        {
            _maintenancePhase ??= _meter.CreateObservableGauge(
                "odc.maintenance.phase",
                phase,
                description: "The maintenance of the cabinet: 0 none, 1 announced, 2 read-only, 3 closed.");
        }
    }
}

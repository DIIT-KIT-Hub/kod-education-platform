using System.ComponentModel.DataAnnotations;

namespace ODC.Web.Telemetry;

/// <summary>
/// The settings of OpenTelemetry (section <c>Telemetry</c>). Where the traces, metrics and logs go is the standard
/// configuration of every OpenTelemetry SDK (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>, <c>OTEL_EXPORTER_OTLP_PROTOCOL</c>,
/// <c>OTEL_EXPORTER_OTLP_HEADERS</c>, <c>OTEL_SERVICE_NAME</c>, <c>OTEL_RESOURCE_ATTRIBUTES</c>: environment variables or
/// keys of the configuration): without an endpoint nothing is exported, while the traces still give every log line,
/// audit entry and error answer the identifier of its request.
/// </summary>
internal sealed class TelemetryOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Telemetry";

    /// <summary>
    /// Gets or sets the service name of the resource (<c>service.name</c>) unless <c>OTEL_SERVICE_NAME</c> names one.
    /// </summary>
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string ServiceName { get; set; } = "odc";

    /// <summary>
    /// Gets or sets the share of the traces that begin here which are recorded and exported (head sampling, 0–1); a trace
    /// keeps the decision of its parent.
    /// </summary>
    [Range(0d, 1d)]
    public double TraceSamplingRatio { get; set; } = 1d;

    /// <summary>
    /// Gets or sets a value indicating whether the <c>traceparent</c> header of an incoming request continues its trace.
    /// Off by default: a browser or anyone on the Internet could otherwise choose the trace identifiers of the cabinet's
    /// requests (and of the audit entries that name them) and their sampling. Turn it on only behind a gateway that
    /// sets the header itself.
    /// </summary>
    public bool TrustIncomingTraceContext { get; set; }
}

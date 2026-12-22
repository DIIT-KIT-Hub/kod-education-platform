using System.Diagnostics;

namespace ODC.Web.Telemetry;

/// <summary>
/// A propagator that writes nothing and reads at most the trace: outgoing calls (the providers of the signing relay, the
/// trust list's publisher) learn no identifier of the cabinet's traces, incoming requests begin traces of their own
/// instead of continuing one a caller chose — unless the callers are trusted, and then only <c>traceparent</c> and
/// <c>tracestate</c> are read, never baggage.
/// </summary>
/// <param name="readTrace">Whether the trace of an incoming request is continued.</param>
internal sealed class ClosedPropagator(bool readTrace = false) : DistributedContextPropagator
{
    /// <summary>
    /// The propagator of the W3C trace context that reads the trace when it is trusted.
    /// </summary>
    private static readonly DistributedContextPropagator W3C = CreateW3CPropagator();

    /// <inheritdoc />
    public override IReadOnlyCollection<string> Fields { get; } = [];

    /// <inheritdoc />
    public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter) => null;

    /// <inheritdoc />
    public override void ExtractTraceIdAndState(object? carrier, PropagatorGetterCallback? getter, out string? traceId, out string? traceState)
    {
        if (readTrace)
        {
            W3C.ExtractTraceIdAndState(carrier, getter, out traceId, out traceState);
            return;
        }

        traceId = null;
        traceState = null;
    }

    /// <inheritdoc />
    public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter)
    {
        // Nothing leaves.
    }
}

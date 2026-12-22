using System.Diagnostics;
using OpenTelemetry.Trace;

namespace ODC.Web.Telemetry;

/// <summary>
/// Samples the traces that begin here at a ratio and keeps the decision of a parent, but never records a client span that
/// belongs to no trace: the queries the background services repeat every few seconds (the outbox, the e-mail queue, the
/// clean-ups), the writes of the log's own sink and the statements of the start would otherwise bury the requests. Work
/// worth following in the background opens a span of its own first (an outbox delivery), and its queries go with it.
/// </summary>
/// <param name="ratio">The share of the new traces that are recorded.</param>
internal sealed class ScopedSampler(double ratio) : Sampler
{
    /// <summary>
    /// The sampler of everything else: the parent's decision, else the ratio.
    /// </summary>
    private readonly Sampler _inner = new ParentBasedSampler(new TraceIdRatioBasedSampler(ratio));

    /// <inheritdoc />
    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters)
    {
        if (samplingParameters.ParentContext.TraceId == default && samplingParameters.Kind == ActivityKind.Client)
        {
            return new SamplingResult(SamplingDecision.Drop);
        }

        return _inner.ShouldSample(samplingParameters);
    }
}

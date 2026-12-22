using System.Diagnostics;
using System.Reflection;

namespace ODC.Platform.Infrastructure.Telemetry;

/// <summary>
/// The cabinet's own traces (OpenTelemetry through <see cref="System.Diagnostics"/>): one <see cref="ActivitySource"/>
/// named <see cref="Name"/>, which the host adds to its tracer, and the names of the attributes the cabinet sets. A span
/// is started only where it explains where the time of a request or of the background work went: every command and query
/// of the pipeline (<c>LoggingDecorator</c>), every delivery of an integration event (<c>OutboxDelivery</c>, continuing the
/// trace of the request that wrote it). Attribute names follow the OpenTelemetry semantic conventions where one exists
/// (<c>error.type</c>, <c>user.id</c>, <c>messaging.*</c>) and carry the <c>odc.</c> prefix otherwise; none holds text a
/// person typed, an e-mail address or a secret.
/// </summary>
public static class OdcTelemetry
{
    /// <summary>
    /// The name of the cabinet's activity source and meter.
    /// </summary>
    public const string Name = "ODC";

    /// <summary>
    /// The request's name (<c>CreateDocument</c>): a short, bounded set.
    /// </summary>
    public const string RequestName = "odc.request.name";

    /// <summary>
    /// <c>command</c> or <c>query</c>.
    /// </summary>
    public const string RequestKind = "odc.request.kind";

    /// <summary>
    /// How a request ended: <c>success</c>, <c>failure</c> (a result with an error) or <c>exception</c>.
    /// </summary>
    public const string Outcome = "odc.outcome";

    /// <summary>
    /// The code of the organization of a request (never on a metric: unbounded).
    /// </summary>
    public const string Organization = "odc.organization.code";

    /// <summary>
    /// The class of an error: the error code of a failed result or the type of an exception (semantic conventions).
    /// </summary>
    public const string ErrorType = "error.type";

    /// <summary>
    /// The signed-in person's identifier (semantic conventions; never on a metric).
    /// </summary>
    public const string UserId = "user.id";

    /// <summary>
    /// The version of the cabinet (the informational version: the release and the commit).
    /// </summary>
    public static readonly string Version = typeof(OdcTelemetry).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(OdcTelemetry).Assembly.GetName().Version?.ToString()
        ?? "0.0.0";

    /// <summary>
    /// The activity source of the cabinet's spans. <see cref="ActivitySource.StartActivity(string, ActivityKind)"/> answers
    /// <see langword="null"/> while nothing listens or the trace is not sampled: every use is null-conditional.
    /// </summary>
    public static readonly ActivitySource Source = new(Name, Version);

    /// <summary>
    /// The trace identifier of the current activity (32 hexadecimal digits), the one key that joins the answer a person
    /// saw (<c>traceId</c> of a problem), the log lines of the request, its spans and its audit entries; or
    /// <see langword="null"/> outside an activity.
    /// </summary>
    /// <returns>The identifier, or null.</returns>
    public static string? CurrentTraceId()
        => Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity && activity.TraceId != default ? activity.TraceId.ToHexString() : null;

    /// <summary>
    /// The W3C <c>traceparent</c> of the current activity, kept with work that runs later (an outbox message) so that work
    /// continues the trace; or <see langword="null"/> outside an activity.
    /// </summary>
    /// <returns>The value, or null.</returns>
    public static string? CurrentTraceParent()
        => Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity && activity.TraceId != default ? activity.Id : null;

    /// <summary>
    /// Marks a span as failed with the class of its error (OpenTelemetry: the status is set only for what the server
    /// failed at, never for a refusal it answered on purpose).
    /// </summary>
    /// <param name="activity">The span, or null.</param>
    /// <param name="errorType">The class of the error.</param>
    public static void Fail(Activity? activity, string errorType)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag(ErrorType, errorType);
        activity.SetStatus(ActivityStatusCode.Error, errorType);
    }
}

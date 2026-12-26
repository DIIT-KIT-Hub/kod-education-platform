using ODC.Web.Hosting;

namespace ODC.Web.Telemetry;

/// <summary>
/// Where the OpenTelemetry signals go, read from the standard keys (<c>OTEL_EXPORTER_OTLP_*</c>, as environment
/// variables or in the configuration): the SDK reads them for the traces and the metrics, and Serilog's sink gets the same
/// values for the logs, so one setting sends all three to one collector. A signal's own variable
/// (<c>OTEL_EXPORTER_OTLP_LOGS_ENDPOINT</c> and the like) goes before the common one, as the specification says.
/// </summary>
/// <param name="Endpoint">The collector's address.</param>
/// <param name="LogsEndpoint">The whole address of the logs when they go elsewhere, else null.</param>
/// <param name="HttpProtobuf">Whether the logs go by <c>http/protobuf</c> (else gRPC, the .NET SDK's default).</param>
/// <param name="Headers">The headers of every export of the logs (an API key of the collector).</param>
internal sealed record OtlpSettings(Uri Endpoint, Uri? LogsEndpoint, bool HttpProtobuf, IReadOnlyDictionary<string, string> Headers)
{
    /// <summary>
    /// The key of the collector's address.
    /// </summary>
    public const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>
    /// The key of the logs' own address.
    /// </summary>
    public const string LogsEndpointKey = "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT";

    /// <summary>
    /// Every key that names an address the signals go to.
    /// </summary>
    private static readonly string[] EndpointKeys = [EndpointKey, "OTEL_EXPORTER_OTLP_TRACES_ENDPOINT", "OTEL_EXPORTER_OTLP_METRICS_ENDPOINT", LogsEndpointKey];

    /// <summary>
    /// Reads the settings.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="development">Whether the host runs in Development.</param>
    /// <returns>The settings, or null when no collector is configured or the start is about to refuse its address (the
    /// refusal itself is logged, and must not go there).</returns>
    public static OtlpSettings? Read(IConfiguration configuration, bool development)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (string.IsNullOrWhiteSpace(configuration[EndpointKey]) || RefusalOf(configuration, development) is not null)
        {
            return null;
        }

        var logs = configuration[LogsEndpointKey];
        var protocol = FirstOf(configuration["OTEL_EXPORTER_OTLP_LOGS_PROTOCOL"], configuration["OTEL_EXPORTER_OTLP_PROTOCOL"]);
        return new OtlpSettings(
            new Uri(configuration[EndpointKey]!, UriKind.Absolute),
            string.IsNullOrWhiteSpace(logs) ? null : new Uri(logs, UriKind.Absolute),
            string.Equals(protocol, "http/protobuf", StringComparison.OrdinalIgnoreCase),
            PairsOf(FirstOf(configuration["OTEL_EXPORTER_OTLP_LOGS_HEADERS"], configuration["OTEL_EXPORTER_OTLP_HEADERS"]), StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Why the start refuses the collectors' addresses: one that is no http or https address, in every environment (it
    /// would send nothing without a word), or one on another machine without TLS, outside Development.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="development">Whether the host runs in Development.</param>
    /// <returns>The refusal naming the variable, or null.</returns>
    public static string? RefusalOf(IConfiguration configuration, bool development)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        foreach (var key in EndpointKeys)
        {
            var value = configuration[key];
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("https" or "http"))
            {
                return $"{key} must be the absolute address of the OpenTelemetry collector (https://host:4317).";
            }

            if (!development && endpoint.Scheme != "https" && !SettingsValidation.IsLocal(endpoint.Host))
            {
                return $"{key} names a collector on another machine without TLS: the logs, the traces and the collector's key would travel in the clear. Use https:// or a collector on this machine that sends them on.";
            }
        }

        return null;
    }

    /// <summary>
    /// Reads pairs in the form of the specification: <c>key=value</c> separated by commas, values percent-encoded.
    /// </summary>
    /// <param name="value">The setting.</param>
    /// <param name="names">How the names compare.</param>
    /// <returns>The pairs.</returns>
    internal static Dictionary<string, string> PairsOf(string? value, StringComparer names)
    {
        var pairs = new Dictionary<string, string>(names);
        foreach (var pair in (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
            {
                pairs[pair[..separator].Trim()] = Uri.UnescapeDataString(pair[(separator + 1)..].Trim());
            }
        }

        return pairs;
    }

    /// <summary>
    /// The first value that is set.
    /// </summary>
    /// <param name="own">The signal's own value.</param>
    /// <param name="common">The common one.</param>
    /// <returns>The value, or null.</returns>
    private static string? FirstOf(string? own, string? common) => string.IsNullOrWhiteSpace(own) ? common : own;
}

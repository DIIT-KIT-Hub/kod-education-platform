namespace ODC.Web.Telemetry;

/// <summary>
/// Where the OpenTelemetry signals go, read from the standard keys (<c>OTEL_EXPORTER_OTLP_*</c>, as environment
/// variables or in the configuration): the SDK reads them for the traces and the metrics, and Serilog's sink gets the same
/// values for the logs, so one setting sends all three to one collector.
/// </summary>
/// <param name="Endpoint">The collector's address.</param>
/// <param name="HttpProtobuf">Whether the protocol is <c>http/protobuf</c> (else gRPC, the .NET SDK's default).</param>
/// <param name="Headers">The headers of every export (an API key of the collector).</param>
internal sealed record OtlpSettings(Uri Endpoint, bool HttpProtobuf, IReadOnlyDictionary<string, string> Headers)
{
    /// <summary>
    /// The key of the collector's address.
    /// </summary>
    public const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>
    /// Reads the settings.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The settings, or null when no collector is configured.</returns>
    public static OtlpSettings? Read(IConfiguration configuration)
    {
        if (!Uri.TryCreate(configuration[EndpointKey], UriKind.Absolute, out var endpoint))
        {
            return null;
        }

        var httpProtobuf = string.Equals(configuration["OTEL_EXPORTER_OTLP_PROTOCOL"], "http/protobuf", StringComparison.OrdinalIgnoreCase);
        return new OtlpSettings(endpoint, httpProtobuf, HeadersOf(configuration["OTEL_EXPORTER_OTLP_HEADERS"]));
    }

    /// <summary>
    /// Reads the headers in the form of the specification: <c>key=value</c> pairs separated by commas, values
    /// percent-encoded.
    /// </summary>
    /// <param name="value">The setting.</param>
    /// <returns>The headers.</returns>
    internal static Dictionary<string, string> HeadersOf(string? value)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
            {
                headers[pair[..separator].Trim()] = Uri.UnescapeDataString(pair[(separator + 1)..].Trim());
            }
        }

        return headers;
    }
}

namespace ODC.Web.Telemetry;

/// <summary>
/// The resource every signal names itself by: the OpenTelemetry SDK takes it for the traces and the metrics and Serilog's
/// sink for the logs, so the three of one process meet in the collector under the same <c>service.name</c>,
/// <c>service.instance.id</c> and <c>deployment.environment.name</c>. What the cabinet says of itself gives way to
/// <c>OTEL_RESOURCE_ATTRIBUTES</c>, and that to <c>OTEL_SERVICE_NAME</c>, as the specification orders them.
/// </summary>
internal static class TelemetryResource
{
    /// <summary>
    /// The attribute of the service's name.
    /// </summary>
    public const string ServiceName = "service.name";

    /// <summary>
    /// The attribute that tells the processes of one service apart.
    /// </summary>
    public const string ServiceInstance = "service.instance.id";

    /// <summary>
    /// The attribute of the environment.
    /// </summary>
    public const string DeploymentEnvironment = "deployment.environment.name";

    /// <summary>
    /// The attributes of this process.
    /// </summary>
    /// <param name="configuration">The configuration (the environment variables among it).</param>
    /// <param name="serviceName">The service's name of the settings (<see cref="TelemetryOptions.ServiceName"/>).</param>
    /// <param name="process">The process of the cabinet (<c>ServiceNames</c>): a web process and a worker of one machine
    /// are two instances.</param>
    /// <param name="environment">The host environment's name.</param>
    /// <param name="version">The cabinet's version.</param>
    /// <returns>The attributes by name.</returns>
    public static Dictionary<string, object> Of(IConfiguration configuration, string serviceName, string process, string environment, string version)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var attributes = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [ServiceName] = serviceName,
            ["service.version"] = version,
            [ServiceInstance] = string.Equals(process, Logging.ServiceNames.All, StringComparison.Ordinal) ? Environment.MachineName : $"{Environment.MachineName}-{process}",
            [DeploymentEnvironment] = environment,
        };
        foreach (var (name, value) in OtlpSettings.PairsOf(configuration["OTEL_RESOURCE_ATTRIBUTES"], StringComparer.Ordinal))
        {
            attributes[name] = value;
        }

        if (configuration["OTEL_SERVICE_NAME"] is { Length: > 0 } named)
        {
            attributes[ServiceName] = named;
        }

        return attributes;
    }
}

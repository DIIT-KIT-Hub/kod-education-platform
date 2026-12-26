using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using ODC.Web.Telemetry;
using OpenTelemetry.Resources;

namespace ODC.Web.UnitTests.Telemetry;

/// <summary>
/// Where the traces, the metrics and the logs may go and how a process names itself in all three.
/// </summary>
public sealed class TelemetrySettingsTests
{
    [Theory]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "https://collector.example.gov.ua:4317", true)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "http://localhost:4317", true)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:4318", true)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "http://[::1]:4318", true)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "", true)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "http://otel-collector:4317", false)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "http://10.0.0.5:4317", false)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_TRACES_ENDPOINT", "http://otel-collector:4318/v1/traces", false)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_METRICS_ENDPOINT", "http://otel-collector:4318/v1/metrics", false)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "http://otel-collector:4318/v1/logs", false)]
    [InlineData("Production", "OTEL_EXPORTER_OTLP_ENDPOINT", "otel-collector:4317", false)]
    [InlineData("Development", "OTEL_EXPORTER_OTLP_ENDPOINT", "http://otel-collector:4317", true)]
    [InlineData("Development", "OTEL_EXPORTER_OTLP_ENDPOINT", "otel-collector:4317", false)]
    public void A_collector_on_another_machine_needs_tls_outside_development(string environment, string key, string value, bool valid)
    {
        var configuration = Configuration((key, value));

        var result = new TelemetrySettings(new HostingEnvironment { EnvironmentName = environment }, configuration).Validate(null, new TelemetryOptions());

        Assert.Equal(valid, result.Succeeded);
        if (!valid)
        {
            Assert.Contains(key, result.FailureMessage, StringComparison.Ordinal);
            Assert.DoesNotContain(value, result.FailureMessage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Nothing_goes_to_a_collector_the_start_is_about_to_refuse()
    {
        Assert.Null(OtlpSettings.Read(Configuration(("OTEL_EXPORTER_OTLP_ENDPOINT", "http://otel-collector:4317")), development: false));
        Assert.Null(OtlpSettings.Read(Configuration(("OTEL_EXPORTER_OTLP_ENDPOINT", "https://collector.example.gov.ua"), ("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "http://otel-collector:4317")), development: false));
        Assert.Null(OtlpSettings.Read(Configuration(), development: false));
        Assert.NotNull(OtlpSettings.Read(Configuration(("OTEL_EXPORTER_OTLP_ENDPOINT", "http://otel-collector:4317")), development: true));
    }

    [Fact]
    public void The_logs_take_their_own_variables_before_the_common_ones()
    {
        var common = OtlpSettings.Read(
            Configuration(("OTEL_EXPORTER_OTLP_ENDPOINT", "https://collector.example.gov.ua:4317"), ("OTEL_EXPORTER_OTLP_HEADERS", "api-key=a%20b, tenant = odc ")),
            development: false)!;
        Assert.Equal((null, false), (common.LogsEndpoint, common.HttpProtobuf));
        Assert.Equal([("api-key", "a b"), ("tenant", "odc")], common.Headers.Select(static h => (h.Key, h.Value)));

        var own = OtlpSettings.Read(
            Configuration(
                ("OTEL_EXPORTER_OTLP_ENDPOINT", "https://collector.example.gov.ua:4317"),
                ("OTEL_EXPORTER_OTLP_HEADERS", "api-key=common"),
                ("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "https://logs.example.gov.ua/v1/logs"),
                ("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "http/protobuf"),
                ("OTEL_EXPORTER_OTLP_LOGS_HEADERS", "api-key=logs")),
            development: false)!;
        Assert.Equal((new Uri("https://logs.example.gov.ua/v1/logs"), true), (own.LogsEndpoint, own.HttpProtobuf));
        Assert.Equal("logs", own.Headers["api-key"]);
    }

    [Fact]
    public void The_operators_attributes_win_over_the_cabinets_own()
    {
        var own = TelemetryResource.Of(Configuration(), "odc", "all", "Production", "1.2.3");
        Assert.Equal(("odc", "1.2.3", Environment.MachineName, "Production"), (own["service.name"], own["service.version"], own["service.instance.id"], own["deployment.environment.name"]));

        // A web process and a worker of one machine are two instances.
        Assert.Equal($"{Environment.MachineName}-worker", TelemetryResource.Of(Configuration(), "odc", "worker", "Production", "1.2.3")["service.instance.id"]);

        var configured = TelemetryResource.Of(
            Configuration(("OTEL_RESOURCE_ATTRIBUTES", "service.name=ignored,service.instance.id=node-1,deployment.environment=test%201"), ("OTEL_SERVICE_NAME", "cabinet")),
            "odc",
            "web",
            "Production",
            "1.2.3");
        Assert.Equal(("cabinet", "node-1", "test 1"), (configured["service.name"], configured["service.instance.id"], configured["deployment.environment"]));

        // The SDK keeps them over what it finds by itself (the resource of the traces and the metrics).
        var resource = ResourceBuilder.CreateDefault().AddAttributes(configured).Build();
        Assert.All(configured, attribute => Assert.Equal(attribute.Value, resource.Attributes.Single(a => a.Key == attribute.Key).Value));
    }

    /// <summary>
    /// A configuration of a few settings.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The configuration.</returns>
    private static IConfiguration Configuration(params (string Key, string Value)[] settings)
        => new ConfigurationBuilder().AddInMemoryCollection(settings.Select(static s => KeyValuePair.Create<string, string?>(s.Key, s.Value))).Build();
}

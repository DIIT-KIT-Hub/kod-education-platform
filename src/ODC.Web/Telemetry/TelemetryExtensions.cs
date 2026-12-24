using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Web.Realtime;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ODC.Web.Telemetry;

/// <summary>
/// OpenTelemetry of the cabinet: traces (the API's requests, each command and query of the pipeline, the deliveries of
/// the outbox, the database and outgoing HTTP calls under them), metrics (ASP.NET Core, Kestrel, the runtime, HttpClient,
/// Npgsql, EF Core, Identity and the cabinet's own meter <c>ODC</c>) and — through Serilog's sink, in
/// <c>LoggingExtensions</c> — the logs, all to the collector of <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>. The traces are kept
/// without a collector too: their identifiers join a request's log lines, its audit entries and the <c>traceId</c> of its
/// error answer.
/// </summary>
internal static class TelemetryExtensions
{
    /// <param name="builder">The web application builder.</param>
    extension(WebApplicationBuilder builder)
    {
        /// <summary>
        /// Adds OpenTelemetry.
        /// </summary>
        /// <returns>The builder.</returns>
        public WebApplicationBuilder AddApplicationTelemetry()
        {
            var options = builder.Configuration.GetSection(TelemetryOptions.SectionName).Get<TelemetryOptions>() ?? new TelemetryOptions();
            builder.Services.AddOptions<TelemetryOptions>().BindConfiguration(TelemetryOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
            ClosePropagation(builder.Services, options.TrustIncomingTraceContext);

            var telemetry = builder.Services.AddOpenTelemetry()
                .ConfigureResource(resource => resource
                    .AddService(ServiceNameOf(builder.Configuration, options), serviceVersion: OdcTelemetry.Version, serviceInstanceId: Environment.MachineName)
                    .AddAttributes([new KeyValuePair<string, object>("deployment.environment.name", builder.Environment.EnvironmentName)]))
                .WithTracing(tracing => tracing
                    .SetSampler(new ScopedSampler(Math.Clamp(options.TraceSamplingRatio, 0d, 1d)))
                    .AddSource(OdcTelemetry.Name)
                    .AddAspNetCoreInstrumentation(static aspNetCore => aspNetCore.Filter = static context => IsTraced(context.Request.Path))
                    .AddHttpClientInstrumentation()
                    .AddNpgsql()
                    .AddProcessor(new SecretStatementRedactor())
                    .AddProcessor(new OutgoingAddressRedactor())
                    .AddProcessor(new IncomingAddressRedactor()));

            if (OtlpSettings.Read(builder.Configuration) is not null)
            {
                telemetry
                    .WithMetrics(static metrics => metrics
                        .AddMeter(OdcTelemetry.Name, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Identity")
                        .AddAspNetCoreInstrumentation()
                        .AddHttpClientInstrumentation()
                        .AddRuntimeInstrumentation()
                        .AddNpgsqlInstrumentation())
                    .UseOtlpExporter();
            }

            return builder;
        }
    }

    /// <summary>
    /// The service name of the resource: <c>OTEL_SERVICE_NAME</c>, else the setting.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The name.</returns>
    internal static string ServiceNameOf(IConfiguration configuration, TelemetryOptions options)
        => configuration["OTEL_SERVICE_NAME"] is { Length: > 0 } name ? name : options.ServiceName;

    /// <summary>
    /// Whether a request is traced: the API (at an organization's address too), not the real-time connection that stays
    /// open as long as its page, nor the client's files, images or health probes. A request not traced still has the
    /// identifier its log lines and audit entries carry; it is only not recorded.
    /// </summary>
    /// <param name="path">The path of the request as it arrived (before the organization's prefix is taken off).</param>
    /// <returns>The result.</returns>
    internal static bool IsTraced(PathString path)
    {
        var value = path.Value ?? string.Empty;
        if (value.StartsWith("/o/", StringComparison.OrdinalIgnoreCase))
        {
            var end = value.IndexOf('/', 3);
            value = end < 0 ? string.Empty : value[end..];
        }

        var local = new PathString(value);
        return local.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            && !local.StartsWithSegments(LiveHub.Route, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Decides what trace context crosses the cabinet's edge. Nothing leaves: the outgoing calls go to third parties (the
    /// signing providers, the trust list's publisher), which have no business with the cabinet's traces. Nothing comes in
    /// unless the setting trusts the callers (a gateway that sets <c>traceparent</c> itself): a browser could otherwise
    /// choose the identifiers the audit entries carry and force every trace to be sampled. Both the host (the
    /// propagator of the service collection, which begins a request's activity) and OpenTelemetry's instrumentation of
    /// ASP.NET Core (the SDK's default propagator, which reads the headers again) are set; baggage is never read.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="trustIncoming">Whether incoming trace context is continued.</param>
    private static void ClosePropagation(IServiceCollection services, bool trustIncoming)
    {
        DistributedContextPropagator.Current = new ClosedPropagator();
        services.RemoveAll<DistributedContextPropagator>();
        services.AddSingleton<DistributedContextPropagator>(new ClosedPropagator(trustIncoming));
        Sdk.SetDefaultTextMapPropagator(trustIncoming ? new TraceContextPropagator() : new CompositeTextMapPropagator([]));
    }
}

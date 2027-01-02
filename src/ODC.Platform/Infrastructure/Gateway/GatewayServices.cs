using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Gateway;

/// <summary>
/// Registers the client of the notification gateway.
/// </summary>
internal static class GatewayServices
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the settings, the client and, when a gateway is configured, its readiness check.
        /// </summary>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddGateway(IConfiguration configuration)
        {
            var section = configuration.GetSection(GatewayOptions.SectionName);
            services.AddOptions<GatewayOptions>().Bind(section).ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton<IValidateOptions<GatewayOptions>, GatewaySettings>();
            services.AddSingleton<GatewayClient>();

            // The deadline is the client's own: it covers the whole exchange, the answer's body too.
            services.AddHttpClient(GatewayClient.HttpClientName, static client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(static provider =>
                {
                    var options = provider.GetRequiredService<IOptions<GatewayOptions>>().Value;
                    return ProcessingHandler.Create(options.ClientCertificatePath, options.ClientCertificateKeyPath, options.CertificateAuthorityPath);
                })
                .SetHandlerLifetime(TimeSpan.FromMinutes(10))
                .RemoveAllLoggers();

            if (!string.IsNullOrWhiteSpace(section[nameof(GatewayOptions.Url)]))
            {
                services.AddHealthChecks().AddCheck<GatewayHealthCheck>("gateway", tags: [HealthCheckTags.Ready]);
            }

            return services;
        }
    }
}

using Microsoft.Extensions.Options;
using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// Registers the client of the processing service.
/// </summary>
internal static class ProcessingServices
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the settings, the client and, when a service is configured, its readiness check.
        /// </summary>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddProcessing(IConfiguration configuration)
        {
            var section = configuration.GetSection(ProcessingOptions.SectionName);
            services.AddOptions<ProcessingOptions>().Bind(section).ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton<IValidateOptions<ProcessingOptions>, ProcessingSettings>();
            services.AddSingleton<ProcessingClient>();

            // The deadline is the client's own: it covers the whole exchange, the answer's body too.
            services.AddHttpClient(ProcessingClient.HttpClientName, static client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(static provider => ProcessingHandler.Create(provider.GetRequiredService<IOptions<ProcessingOptions>>().Value))
                .SetHandlerLifetime(TimeSpan.FromMinutes(10))
                .RemoveAllLoggers();

            if (!string.IsNullOrWhiteSpace(section[nameof(ProcessingOptions.Url)]))
            {
                services.AddHealthChecks().AddCheck<ProcessingHealthCheck>("processing", tags: [HealthCheckTags.Ready]);
            }

            return services;
        }
    }
}

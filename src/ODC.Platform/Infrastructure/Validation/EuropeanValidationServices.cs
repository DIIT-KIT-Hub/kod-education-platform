using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// Registers the client of the European validation service.
/// </summary>
internal static class EuropeanValidationServices
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the settings, the client and, when a service is configured, its readiness check.
        /// </summary>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddEuropeanValidation(IConfiguration configuration)
        {
            var section = configuration.GetSection(EuropeanValidationOptions.SectionName);
            services.AddOptions<EuropeanValidationOptions>().Bind(section).ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton<IValidateOptions<EuropeanValidationOptions>, EuropeanValidationSettings>();
            services.AddSingleton<RemoteEuropeanValidator>();
            services.AddSingleton<IEuropeanValidator>(static provider => provider.GetRequiredService<RemoteEuropeanValidator>());

            // The deadline is the client's own: it covers the whole exchange, the answer's body too.
            services.AddHttpClient(RemoteEuropeanValidator.HttpClientName, static client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(static provider =>
                {
                    var options = provider.GetRequiredService<IOptions<EuropeanValidationOptions>>().Value;
                    return ProcessingHandler.Create(options.ClientCertificatePath, options.ClientCertificateKeyPath, options.CertificateAuthorityPath);
                })
                .SetHandlerLifetime(TimeSpan.FromMinutes(10))
                .RemoveAllLoggers();

            if (!string.IsNullOrWhiteSpace(section[nameof(EuropeanValidationOptions.Url)]))
            {
                services.AddHealthChecks().AddCheck<EuropeanValidationHealthCheck>("validation", tags: [HealthCheckTags.Ready]);
            }

            return services;
        }
    }
}

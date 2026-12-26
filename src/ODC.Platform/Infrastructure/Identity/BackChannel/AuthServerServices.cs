using Microsoft.Extensions.Options;
using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// Registers the channel between the web processes and the authentication server.
/// </summary>
internal static class AuthServerServices
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the settings with their check by the role of the process (a start runs it, not the registration).
        /// </summary>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddAuthServerSettings(IConfiguration configuration)
        {
            services.AddOptions<AuthServerOptions>().Bind(configuration.GetSection(AuthServerOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton<IValidateOptions<AuthServerOptions>>(new AuthServerSettings(services.FindProcessRole()));
            return services;
        }

        /// <summary>
        /// Adds the client a web process asks the authentication server with. The deadline is the client's own: it covers the
        /// whole exchange, the answer's body too.
        /// </summary>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddAuthServerClient()
        {
            services.AddSingleton<AuthServerClient>();
            services.AddHttpClient(AuthServerClient.HttpClientName, static client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(static provider => AuthServerHandler.Create(provider.GetRequiredService<IOptions<AuthServerOptions>>().Value))
                .SetHandlerLifetime(TimeSpan.FromMinutes(10))
                .RemoveAllLoggers();
            return services;
        }
    }
}

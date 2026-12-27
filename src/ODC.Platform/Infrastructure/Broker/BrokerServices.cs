using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Messaging;
using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// Registers the broker between the processes and the outbox that uses it.
/// </summary>
internal static class BrokerServices
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the signals, the pointers and — only when a broker is configured — the connection with its health check.
        /// </summary>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddBroker(IConfiguration configuration)
        {
            services.Configure<BrokerOptions>(configuration.GetSection(BrokerOptions.SectionName));
            services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.SectionName));

            // Without a broker nothing leaves BrokerOutgoing and nobody calls a subscriber: every process works alone.
            services.AddSingleton<BrokerOutgoing>();
            services.AddSingleton<Signals>();
            services.AddSingleton<ISignals>(static provider => provider.GetRequiredService<Signals>());
            services.AddSingleton<PointerDelivery>();
            services.AddScoped<BrokerOutbox>();

            // Read here: the role is asked only in the mode that depends on it. A value that is no mode stops the start in the
            // check of the settings, which says so better than a failure here.
            if (Enum.TryParse<OutboxDeliveryMode>(configuration[OutboxOptions.DeliveryKey], ignoreCase: true, out var mode) && mode == OutboxDeliveryMode.Broker)
            {
                services.AddScoped<IIntegrationEventOutbox>(static provider => provider.GetRequiredService<IProcessRole>().AnswersRequests
                    ? provider.GetRequiredService<BrokerOutbox>()
                    : provider.GetRequiredService<OutboxDelivery>());
            }
            else
            {
                services.AddScoped<IIntegrationEventOutbox>(static provider => provider.GetRequiredService<OutboxDelivery>());
            }

            if (!string.IsNullOrWhiteSpace(configuration[BrokerOptions.HostKey]))
            {
                services.AddBackgroundWork<BrokerService>(WorkPlace.Every, DuringMaintenance.Continues);
                services.AddHealthChecks().AddCheck<BrokerHealthCheck>("broker", tags: [HealthCheckTags.Ready]);
            }

            return services;
        }
    }
}

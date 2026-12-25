using System.Net;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Platform.Infrastructure.Net;
using ODC.Platform.Modules;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// The services of the evidence records.
/// </summary>
internal static class PreservationServices
{
    /// <summary>
    /// Registers the services and the options.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddPreservation(this IServiceCollection services)
    {
        services.AddOptions<PreservationOptions>().BindConfiguration(PreservationOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<PreservationOptions>, PreservationSettings>();
        services.AddScoped<EvidenceFiles>();
        services.AddScoped<EvidenceStamper>();
        services.AddScoped<EvidenceVerifier>();
        services.AddSingleton<TimeStampTrust>();
        services.AddSingleton<TimeStampAuthority>();
        services.AddSingleton<EvidenceAlerts>();
        services.AddBackgroundWork<CaseEvidenceService>(WorkPlace.Worker);

        // The alerts are in the memory of the process that stamps, so only its readiness tells them.
        if (services.FindProcessRole().RunsBackgroundWork)
        {
            services.AddHealthChecks().AddCheck<EvidenceHealthCheck>("documents-evidence", tags: [HealthCheckTags.Ready]);
        }

        // To public addresses only, no proxy, no redirects; the deadline of the whole exchange is the caller's.
        services.AddHttpClient(TimeStampAuthority.HttpClientName, static client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                UseCookies = false,
                UseProxy = false,
                ConnectCallback = PublicAddresses.ConnectAsync,
            });
    }
}

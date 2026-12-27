using Microsoft.Extensions.Options;
using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// Registers the malware scanner of the uploads.
/// </summary>
internal static class ScanningServices
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the scanner the settings name (none while the host is empty), the watch over the age of its
        /// signatures and the reminder of the start.
        /// </summary>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddFileScanning(IConfiguration configuration)
        {
            services.Configure<AntivirusOptions>(configuration.GetSection(AntivirusOptions.SectionName));
            services.AddSingleton<IFileScanner>(static provider =>
            {
                var options = provider.GetRequiredService<IOptions<AntivirusOptions>>();
                return options.Value.IsConfigured ? new ClamAvScanner(options, provider.GetRequiredService<TimeProvider>()) : new NoScanner();
            });
            services.AddSingleton<SignatureAge>();
            services.AddBackgroundWork<SignatureAgeService>(WorkPlace.Web, DuringMaintenance.Continues);
            services.AddBackgroundWork<UnscannedUploadsNotice>(WorkPlace.Web, DuringMaintenance.Continues);
            return services;
        }
    }
}

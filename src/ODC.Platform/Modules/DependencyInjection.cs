using Microsoft.Extensions.DependencyInjection.Extensions;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Modules;

/// <summary>
/// Registers the application layer: the pipeline, the platform's access rules and shared services, and every module.
/// </summary>
public static class DependencyInjection
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the use case services, the access rules and the services of every module.
        /// </summary>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddApplication()
        {
            // One process does everything unless the host said otherwise before (Hosting:Role).
            services.AddProcessRole(ProcessRole.All);
            services.AddMessaging(ModuleCatalog.Assemblies);
            services.AddScoped<IPermissionResolver, PermissionResolver>();
            services.AddScoped<IAccessScope, AccessScope>();
            services.AddScoped<AccountPowers>();
            services.AddScoped<Catalog>();
            services.AddScoped<PositionDirectory>();
            services.AddScoped<StorageQuota>();

            // The scan of every upload; without the infrastructure (the unit tests) no scanner is configured.
            services.TryAddSingleton<LogThrottle>();
            services.TryAddSingleton<IFileScanner, NoScanner>();
            services.TryAddSingleton<ScanFairness>();
            services.AddHttpContextAccessor();
            services.AddScoped<UploadScan>();
            services.AddScoped<IUploadScan>(static provider => provider.GetRequiredService<UploadScan>());
            services.AddScoped<MediaLibrary>();

            foreach (var module in ModuleCatalog.All)
            {
                module.AddServices(services);
            }

            return services;
        }
    }
}

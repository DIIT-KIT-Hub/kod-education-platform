using ODC.Web.Messaging;
using ODC.Web.Shared.Access;
using ODC.Web.Shared.Files;
using ODC.Web.Shared.Media;

namespace ODC.Web.Modules;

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
            ModuleCatalog.Use(ApplicationModules.All);
            services.AddMessaging(ModuleCatalog.Assemblies);
            services.AddScoped<IPermissionResolver, PermissionResolver>();
            services.AddScoped<IAccessScope, AccessScope>();
            services.AddScoped<Catalog>();
            services.AddScoped<PositionDirectory>();
            services.AddScoped<AttachmentStore>();
            services.AddScoped<MediaLibrary>();

            foreach (var module in ModuleCatalog.All)
            {
                module.AddServices(services);
            }

            return services;
        }
    }
}

using Microsoft.AspNetCore.Server.Kestrel.Core;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Realtime;
using ODC.Web.Realtime;

namespace ODC.Web.Hosting;

/// <summary>
/// Registers what the host of a process needs by its role (<c>Hosting:Role</c>): the presentation layer of a
/// process that answers requests — the cabinet's or the sign-in's —, or the little a worker has of it.
/// </summary>
internal static class WorkerServiceCollectionExtensions
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the host's services for the role registered before (<see cref="ProcessRoles.AddProcessRole"/>).
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddHostServices(IConfiguration configuration)
            => services.FindProcessRole().AnswersRequests ? services.AddWebServices(configuration) : services.AddWorkerServices(configuration);

        /// <summary>
        /// Adds the host's services of a process that answers nothing but its health: the readiness of what the background
        /// work needs, and the sending of live messages through the backplane. No authentication scheme, antiforgery token,
        /// API or rate limit is among them.
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddWorkerServices(IConfiguration configuration)
        {
            services.AddSingleton<ReadinessReport>();
            services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("databases", tags: [HealthCheckTags.Ready])
                .AddCheck<StorageHealthCheck>("storage", tags: [HealthCheckTags.Ready])
                .AddCheck<BackupHealthCheck>("backups", tags: [HealthCheckTags.Ready]);

            // The hub is mapped nowhere here, so nobody connects; its type alone names the channels of the backplane. It is the
            // web process's own type, with the same JSON, so what is sent here reaches the browsers connected there.
            services.AddSignalR()
                .AddJsonProtocol(static options => WebServiceCollectionExtensions.ConfigureJson(options.PayloadSerializerOptions))
                .AddBackplane(configuration);
            services.AddSingleton<ILiveMessages, LiveMessages>();

            // No connection is open here: those of a sign-in that ends in this process are closed by the web process's check
            // (LiveSignInCheckService), which is named here only so that every process knows the same table of places.
            services.AddBackgroundWork<LiveSignInCheckService>(WorkPlace.Web, DuringMaintenance.Continues);
            services.AddSingleton<LiveConnections>();
            services.AddSingleton<ILiveSignIns>(static sp => sp.GetRequiredService<LiveConnections>());

            // The classes of the sign-in are resolvable and have no scheme to work with.
            services.AddAuthenticationCore();
            services.AddScoped<CurrentUser>();
            services.AddScoped<ICurrentUser>(static sp => sp.GetRequiredService<CurrentUser>());

            services.Configure<KestrelServerOptions>(static options =>
            {
                options.AddServerHeader = false;
                options.Limits.MaxRequestBodySize = 0;
            });
            return services;
        }
    }
}

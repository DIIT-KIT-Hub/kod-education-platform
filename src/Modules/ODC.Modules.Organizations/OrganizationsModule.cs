using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Organizations.Backups.Endpoints;
using ODC.Modules.Organizations.Backups.Options;
using ODC.Modules.Organizations.Backups.Services;
using ODC.Modules.Organizations.Maintenance.Endpoints;
using ODC.Modules.Organizations.Maintenance.Options;
using ODC.Modules.Organizations.Maintenance.Services;
using ODC.Modules.Organizations.Organizations.Endpoints;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Organizations;

/// <summary>
/// The organizations of the platform: the registry as the platform administrator sees it (list, card, suspension,
/// resumption, deletion, password rotation), the backups, and the maintenance of the whole cabinet.
/// </summary>
public sealed class OrganizationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Organizations";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddOptions<BackupRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<BackupRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.BackupRequests;
            options.AddPolicy(BackupRateLimitPolicies.BackupRequests, context => PersonRateLimits.Within(context, BackupRateLimitPolicies.BackupRequests, limit, TimeSpan.FromHours(1)));
        });
        services.AddOptions<MaintenanceRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<MaintenanceRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.MaintenanceChanges;
            options.AddPolicy(MaintenanceRateLimitPolicies.MaintenanceChanges, context => PersonRateLimits.Within(context, MaintenanceRateLimitPolicies.MaintenanceChanges, limit, TimeSpan.FromHours(1)));
        });
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapOrganizations();
        endpoints.MapBackups();
        endpoints.MapMaintenance();
    }
}

using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ODC.Modules.People.Audit.Endpoints;
using ODC.Modules.People.Audit.Services;
using ODC.Modules.People.PermissionCatalog.Endpoints;
using ODC.Modules.People.Roles.Endpoints;
using ODC.Modules.People.Structure.Units.Endpoints;
using ODC.Modules.People.Structure.UnitTypes.Endpoints;
using ODC.Modules.People.Users.Endpoints;
using ODC.Modules.People.Users.Options;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.People;

/// <summary>
/// The people of an organization and its structure: units and unit types, users with their positions and individual
/// permissions (with import and export), roles, the permission catalog and the audit log.
/// </summary>
public sealed class PeopleModule : IModule
{
    /// <inheritdoc />
    public string Name => "People";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<AuditPeople>();
        services.AddScoped<UserDirectory>();
        services.AddSingleton<IUserSpreadsheet, UserSpreadsheet>();
        services.TryAddSingleton<SpreadsheetLane>();

        // The import and its trial run: per person (else per client), so the accounts are not walked file by file.
        services.AddOptions<UserRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<UserRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.UserImports;
            options.AddPolicy(UserRateLimitPolicies.UserImports, context => PersonRateLimits.Within(context, UserRateLimitPolicies.UserImports, limit, TimeSpan.FromHours(1)));
        });
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAuditEntries();
        endpoints.MapPermissions();
        endpoints.MapRoles();
        endpoints.MapUnitTypes();
        endpoints.MapOrganizationUnits();
        endpoints.MapUserExports();
        endpoints.MapUserImports();
        endpoints.MapUsers();
    }
}

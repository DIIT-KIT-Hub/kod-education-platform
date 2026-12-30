using ODC.Modules.People.Audit.Endpoints;
using ODC.Modules.People.Audit.Services;
using ODC.Modules.People.Contracts.Services;
using ODC.Modules.People.PermissionCatalog.Endpoints;
using ODC.Modules.People.Provisioning.Domain;
using ODC.Modules.People.Provisioning.Services;
using ODC.Modules.People.PublicApi;
using ODC.Modules.People.Roles.Endpoints;
using ODC.Modules.People.Structure.Units.Endpoints;
using ODC.Modules.People.Structure.UnitTypes.Endpoints;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Endpoints;
using ODC.Modules.People.Users.Queries.ExportUsers;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;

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
    public ModuleData Data { get; } = new([typeof(ProvisionedAccount)], []);

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<AuditPeople>();
        services.AddScoped<AuditLog>();
        services.AddScoped<UserDirectory>();
        services.AddScoped<ProvisioningRules>();
        services.AddScoped<IAccountProvisioning, AccountProvisioning>();
        services.AddScoped<IAccountTraces, ProvisioningTraces>();
        services.AddSingleton<IUserSpreadsheet, UserSpreadsheet>();
        services.AddScoped<UnfinishedAccounts>();
        services.AddImportJob<UserImportJob>(UserImportJob.Kind);
        services.AddReportJob<ExportUsersQuery>("people.users");
        services.AddScoped<IReportOrderCheck<ExportUsersQuery>, ExportUsersCheck>();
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

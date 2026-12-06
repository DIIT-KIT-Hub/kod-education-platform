using ODC.Modules.People.Users.Services;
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
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<UserDirectory>();
        services.AddSingleton<IUserSpreadsheet, UserSpreadsheet>();
    }
}

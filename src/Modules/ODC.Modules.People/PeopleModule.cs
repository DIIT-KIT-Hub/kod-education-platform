using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.People.Audit.Services;
using ODC.Modules.People.Users.Services;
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
        services.AddSingleton<SpreadsheetLane>();

        // The import and its trial run: per person (else per client), so the accounts are not walked file by file.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.UserImports;
            options.AddPolicy(RateLimitPolicies.UserImports, context => PersonRateLimits.Within(context, RateLimitPolicies.UserImports, limit, TimeSpan.FromHours(1)));
        });
    }
}

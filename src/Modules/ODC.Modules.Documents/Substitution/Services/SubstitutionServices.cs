using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Reassignment.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.PublicApi;
using ODC.Modules.Documents.SignerGroups.Services;
using ODC.Modules.Documents.Substitution.Options;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// The services of the substitution, of the steps addressed to positions and groups and of the replacement of an executor.
/// </summary>
internal static class SubstitutionServices
{
    /// <summary>
    /// Registers the services, the options and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddSubstitution(this IServiceCollection services)
    {
        services.AddScoped<RouteActing>();
        services.AddScoped<RouteAddressing>();
        services.AddScoped<AbsenceDesk>();
        services.AddSingleton<IMemberTraces, AbsenceTraces>();
        services.AddScoped<IStandIns, StandIns>();
        services.AddScoped<SignerGroupService>();
        services.AddScoped<ManagedRoutes>();
        services.AddScoped<IRouteFacts, RouteFacts>();

        services.AddOptions<SubstitutionOptions>().BindConfiguration(SubstitutionOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddScoped<RouteUpkeep>();
        services.AddBackgroundWork<RouteUpkeepService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        services.AddOptions<SubstitutionRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<SubstitutionRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            AddHourly(options, SubstitutionRateLimitPolicies.MemberAbsences, limits.MemberAbsences);
            AddHourly(options, SubstitutionRateLimitPolicies.SignerGroups, limits.SignerGroups);
            AddHourly(options, SubstitutionRateLimitPolicies.DocumentReassignments, limits.DocumentReassignments);
        });
    }

    /// <summary>
    /// Adds a limit per person and hour.
    /// </summary>
    /// <param name="options">The rate limiter.</param>
    /// <param name="policy">The name of the policy.</param>
    /// <param name="limit">The limit.</param>
    private static void AddHourly(RateLimiterOptions options, string policy, int limit)
        => options.AddPolicy(policy, context => PersonRateLimits.Within(context, policy, limit, TimeSpan.FromHours(1)));
}

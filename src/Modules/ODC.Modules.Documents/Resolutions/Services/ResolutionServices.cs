using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.PublicApi;
using ODC.Modules.Documents.Resolutions.Options;
using ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// The services of the resolutions.
/// </summary>
internal static class ResolutionServices
{
    /// <summary>
    /// Registers the services and the rate limit. The reminders run with those of the deadlines
    /// (<c>DeadlineReminderService</c>).
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddResolutions(this IServiceCollection services)
    {
        services.AddScoped<ResolutionDesk>();
        services.AddSingleton<ResolutionStatements>();
        services.AddScoped<ResolutionRegister>();
        services.AddScoped<ResolutionReader>();
        services.AddScoped<ResolutionRows>();
        services.AddScoped<ResolutionReminders>();
        services.AddScoped<IResolutionFacts, ResolutionFacts>();
        services.AddSingleton<IMemberTraces, ResolutionTraces>();
        services.AddReportJob<ExportResolutionsQuery>("documents.resolutions");

        services.AddOptions<ResolutionRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<ResolutionRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.Resolutions;
            options.AddPolicy(
                ResolutionRateLimitPolicies.Resolutions,
                context => PersonRateLimits.Within(context, ResolutionRateLimitPolicies.Resolutions, limit, TimeSpan.FromHours(1)));
        });
    }
}

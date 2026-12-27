using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Deadlines.Services;

/// <summary>
/// The services of the deadlines: the working days, the reminders and the limit of moving them.
/// </summary>
internal static class DeadlineServices
{
    /// <summary>
    /// Registers the services, the options and the rate limit.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDeadlines(this IServiceCollection services)
    {
        services.AddOptions<DeadlineOptions>().BindConfiguration(DeadlineOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddScoped<WorkCalendars>();
        services.AddScoped<DeadlineReminders>();
        services.AddBackgroundWork<DeadlineReminderService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        services.AddOptions<DeadlineRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<DeadlineRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.DocumentDeadlines;
            options.AddPolicy(DeadlineRateLimitPolicies.DocumentDeadlines, context => PersonRateLimits.Within(context, DeadlineRateLimitPolicies.DocumentDeadlines, limit, TimeSpan.FromHours(1)));
        });
    }
}

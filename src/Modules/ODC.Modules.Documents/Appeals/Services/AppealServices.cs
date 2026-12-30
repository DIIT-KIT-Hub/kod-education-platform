using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Queries.ExportAppealReport;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.PublicApi;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// The services of the citizens' appeals.
/// </summary>
internal static class AppealServices
{
    /// <summary>
    /// Registers the services, the settings, the rate limits and the erasure of the applicants. The reminders run with those
    /// of the deadlines (<c>DeadlineReminderService</c>).
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddAppeals(this IServiceCollection services)
    {
        services.AddScoped<AppealDesk>();
        services.AddScoped<AppealCatalogDesk>();
        services.AddScoped<AppealRegister>();
        services.AddScoped<AppealNames>();
        services.AddScoped<AppealCard>();
        services.AddScoped<AppealReport>();
        services.AddScoped<AppealAnswers>();
        services.AddScoped<AppealReminders>();
        services.AddScoped<AppealRetention>();
        services.AddScoped<IAppealFacts, AppealFacts>();
        services.AddScoped<IPersonalDuties, AppealDuties>();
        services.AddReportJob<ExportAppealReportQuery>("documents.appeals");
        services.AddBackgroundWork<AppealRetentionService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        services.AddOptions<AppealOptions>().BindConfiguration(AppealOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<AppealRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<AppealRateLimitOptions>>(static (options, settings) =>
        {
            var changes = settings.Value.Appeals;
            var searches = settings.Value.AppealSearches;
            options.AddPolicy(
                AppealRateLimitPolicies.Appeals,
                context => PersonRateLimits.Within(context, AppealRateLimitPolicies.Appeals, changes, TimeSpan.FromHours(1)));
            options.AddPolicy(
                AppealRateLimitPolicies.Searches,
                context => PersonRateLimits.Within(context, AppealRateLimitPolicies.Searches, searches, TimeSpan.FromMinutes(1)));
        });
    }
}

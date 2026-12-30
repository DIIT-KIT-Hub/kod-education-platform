using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Registration.Options;
using ODC.Modules.Documents.Registration.Queries.ExportJournal;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// The services of the registration.
/// </summary>
internal static class RegistrationServices
{
    /// <summary>
    /// Registers the services and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddRegistration(this IServiceCollection services)
    {
        services.AddScoped<JournalRegistrar>();
        services.AddScoped<RegistrationCompletion>();
        services.AddScoped<RegistrationJournalDesk>();
        services.AddScoped<RegistrationDesk>();
        services.AddScoped<JournalBook>();
        services.AddReportJob<ExportJournalQuery>("documents.journal");
        services.AddScoped<IReportOrderCheck<ExportJournalQuery>, ExportJournalCheck>();

        services.AddOptions<RegistrationRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RegistrationRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(RegistrationRateLimitPolicies.Registrations, context => PersonRateLimits.Within(context, RegistrationRateLimitPolicies.Registrations, limits.Registrations, TimeSpan.FromHours(1)));
            options.AddPolicy(RegistrationRateLimitPolicies.RegistrationJournals, context => PersonRateLimits.Within(context, RegistrationRateLimitPolicies.RegistrationJournals, limits.RegistrationJournals, TimeSpan.FromHours(1)));
        });
    }
}

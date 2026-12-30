using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;
using ODC.Modules.Documents.Counterparties.Options;
using ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// The services of the directory of counterparties.
/// </summary>
internal static class CounterpartyServices
{
    /// <summary>
    /// Registers the services and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddCounterparties(this IServiceCollection services)
    {
        services.AddScoped<CounterpartyDesk>();
        services.AddScoped<CounterpartyDirectory>();
        services.AddReportJob<ExportCounterpartiesQuery>("documents.counterparties");
        services.AddImportJob<CounterpartyImportJob>(CounterpartyImportJob.Kind);

        services.AddOptions<CounterpartyRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<CounterpartyRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(CounterpartyRateLimitPolicies.Counterparties, context => PersonRateLimits.Within(
                context,
                CounterpartyRateLimitPolicies.Counterparties,
                limits.Counterparties,
                TimeSpan.FromHours(1)));
        });
    }
}

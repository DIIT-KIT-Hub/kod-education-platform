using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Counterparties.Options;
using ODC.Platform.Infrastructure.Spreadsheets;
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

        // The lane of the uploaded workbooks is one for the whole server, whichever module reads them.
        services.TryAddSingleton<SpreadsheetLane>();

        services.AddOptions<CounterpartyRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<CounterpartyRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(CounterpartyRateLimitPolicies.Counterparties, context => PersonRateLimits.Within(
                context,
                CounterpartyRateLimitPolicies.Counterparties,
                limits.Counterparties,
                TimeSpan.FromHours(1)));
            options.AddPolicy(CounterpartyRateLimitPolicies.CounterpartyImports, context => PersonRateLimits.Within(
                context,
                CounterpartyRateLimitPolicies.CounterpartyImports,
                limits.CounterpartyImports,
                TimeSpan.FromHours(1)));
        });
    }
}

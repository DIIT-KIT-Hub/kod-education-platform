using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Letterheads.Options;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Letterheads.Services;

/// <summary>
/// The services of the letterheads.
/// </summary>
internal static class LetterheadServices
{
    /// <summary>
    /// Registers the services and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddLetterheads(this IServiceCollection services)
    {
        services.AddScoped<LetterheadService>();
        services.AddScoped<LetterheadTextReader>();

        services.AddOptions<LetterheadRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<LetterheadRateLimitOptions>>(static (options, settings) =>
        {
            var changes = settings.Value.Letterheads;
            var previews = settings.Value.LetterheadPreviews;
            options.AddPolicy(LetterheadRateLimitPolicies.Letterheads, context => PersonRateLimits.Within(context, LetterheadRateLimitPolicies.Letterheads, changes, TimeSpan.FromHours(1)));
            options.AddPolicy(LetterheadRateLimitPolicies.LetterheadPreviews, context => PersonRateLimits.Within(context, LetterheadRateLimitPolicies.LetterheadPreviews, previews, TimeSpan.FromMinutes(1)));
        });
    }
}

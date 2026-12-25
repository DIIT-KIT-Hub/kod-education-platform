using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Annulment.Options;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Annulment.Services;

/// <summary>
/// The services of the annulment of documents by agreement of their parties.
/// </summary>
internal static class AnnulmentServices
{
    /// <summary>
    /// Registers the services, the options and the rate limit.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddAnnulment(this IServiceCollection services)
    {
        services.AddScoped<AnnulmentRules>();
        services.AddScoped<AnnulmentOutcome>();
        services.AddScoped<AnnulmentCard>();

        services.AddOptions<AnnulmentOptions>().BindConfiguration(AnnulmentOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<AnnulmentRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<AnnulmentRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.DocumentAnnulments;
            options.AddPolicy(AnnulmentRateLimitPolicies.DocumentAnnulments, context => PersonRateLimits.Within(context, AnnulmentRateLimitPolicies.DocumentAnnulments, limit, TimeSpan.FromHours(1)));
        });
    }
}

using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Verification.Options;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Verification.Services;

/// <summary>
/// The services of the verification protocol, the public codes and the public page.
/// </summary>
internal static class DocumentVerification
{
    /// <summary>
    /// Registers the services and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDocumentVerification(this IServiceCollection services)
    {
        services.AddSingleton<VerificationCodes>();
        services.AddScoped<VerificationCodeDesk>();
        services.AddScoped<PublicVerification>();

        services.AddOptions<VerificationRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<VerificationRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(VerificationRateLimitPolicies.DocumentVerifications, context => PersonRateLimits.Within(
                context,
                VerificationRateLimitPolicies.DocumentVerifications,
                limits.DocumentVerifications,
                TimeSpan.FromMinutes(10)));
            options.AddPolicy(VerificationRateLimitPolicies.DocumentVerificationCodes, context => PersonRateLimits.Within(
                context,
                VerificationRateLimitPolicies.DocumentVerificationCodes,
                limits.DocumentVerificationCodes,
                TimeSpan.FromHours(1)));
        });
    }
}

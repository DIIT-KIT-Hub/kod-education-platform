using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Capture.Options;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The services of the proposals read in files.
/// </summary>
internal static class CaptureServices
{
    /// <summary>
    /// Registers the services, the options and the rate limit.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDocumentCapture(this IServiceCollection services)
    {
        services.AddOptions<CaptureOptions>().BindConfiguration(CaptureOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<CaptureScanOptions>().BindConfiguration(CaptureScanOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<CaptureScanOptions>, CaptureSettings>();
        services.AddSingleton(static provider => new CaptureLane(provider.GetRequiredService<IOptions<CaptureOptions>>()));
        services.AddSingleton<CaptureReader>();
        services.AddScoped<CounterpartyMatcher>();
        services.AddScoped<DocumentCapture>();
        services.AddScoped<CaptureUploads>();
        services.AddScoped<ContractAmountCheck>();
        services.AddScoped<DuplicateCheck>();

        services.AddOptions<CaptureRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<CaptureRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.DocumentCaptures;
            options.AddPolicy(CaptureRateLimitPolicies.Captures, context => PersonRateLimits.Within(context, CaptureRateLimitPolicies.Captures, limit, TimeSpan.FromHours(1)));
        });
    }
}

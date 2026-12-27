using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Composition.Options;
using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// The services that make the files of documents.
/// </summary>
internal static class CompositionServices
{
    /// <summary>
    /// Registers the services, the settings and the rate limit.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddComposition(this IServiceCollection services)
    {
        services.AddOptions<ConversionOptions>().BindConfiguration(ConversionOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton(static provider => new ConversionLane(provider.GetRequiredService<IOptions<ConversionOptions>>()));
        services.AddSingleton<LibreOfficeConverter>();
        services.AddSingleton<RemoteDocumentConverter>();
        services.AddSingleton<IDocumentConverter>(static provider => provider.GetRequiredService<IOptions<ProcessingOptions>>().Value.IsConfigured
            ? provider.GetRequiredService<RemoteDocumentConverter>()
            : provider.GetRequiredService<LibreOfficeConverter>());
        services.AddBackgroundWork<ConversionCheckService>(WorkPlace.Web, DuringMaintenance.Continues);
        services.AddScoped<CompositionFactsReader>();
        services.AddScoped<DocumentComposer>();
        services.AddScoped<DocumentSources>();

        services.AddOptions<CompositionRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<CompositionRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.DocumentCompositions;
            options.AddPolicy(CompositionRateLimitPolicies.DocumentCompositions, context => PersonRateLimits.Within(context, CompositionRateLimitPolicies.DocumentCompositions, limit, TimeSpan.FromHours(1)));
        });
    }
}

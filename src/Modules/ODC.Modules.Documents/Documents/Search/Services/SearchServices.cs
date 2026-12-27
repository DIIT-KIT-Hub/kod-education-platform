using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The services of the search in the texts of documents.
/// </summary>
internal static class SearchServices
{
    /// <summary>
    /// How many times an hour one person may ask for the index to be made anew.
    /// </summary>
    private const int RebuildsPerHour = 5;

    /// <summary>
    /// Registers the services, the options and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDocumentSearch(this IServiceCollection services)
    {
        services.AddOptions<SearchOptions>().BindConfiguration(SearchOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RecognitionOptions>().BindConfiguration(RecognitionOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<RecognitionOptions>, RecognitionSettings>();
        services.AddSingleton<DocumentIndexQueue>();
        services.AddSingleton(static provider => new TextExtraction(PdfLimits.Default, DocumentText.MaxTextBytes, provider.GetRequiredService<ILogger<TextExtraction>>()));
        services.AddScoped<DocumentTextSearch>();
        services.AddScoped<ManagedTexts>();
        services.AddScoped<DocumentIndexer>();
        services.AddBackgroundWork<DocumentIndexingService>(WorkPlace.Worker, DuringMaintenance.Pauses);
        services.AddSingleton<ITextRecognizer, RemoteTextRecognizer>();
        services.AddScoped<ScanIndexer>();
        services.AddBackgroundWork<ScanIndexingService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.ExpensiveReads;
            options.AddPolicy(SearchRateLimitPolicies.ContentSearch, context => bool.TryParse(context.Request.Query["content"], out var content) && content
                ? PersonRateLimits.Within(context, SearchRateLimitPolicies.ContentSearch, limit, TimeSpan.FromMinutes(1))
                : RateLimitPartition.GetNoLimiter(string.Empty));
            options.AddPolicy(SearchRateLimitPolicies.Rebuild, static context => PersonRateLimits.Within(context, SearchRateLimitPolicies.Rebuild, RebuildsPerHour, TimeSpan.FromHours(1)));
        });
    }
}

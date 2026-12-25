using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Templates.Options;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Templates.Services;

/// <summary>
/// The services of the templates of documents.
/// </summary>
internal static class DocumentTemplateServices
{
    /// <summary>
    /// Registers the services and the rate limit.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDocumentTemplates(this IServiceCollection services)
    {
        services.AddScoped<DocumentTemplateService>();

        services.AddOptions<DocumentTemplateRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<DocumentTemplateRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.DocumentTemplates;
            options.AddPolicy(DocumentTemplateRateLimitPolicies.DocumentTemplates, context => PersonRateLimits.Within(context, DocumentTemplateRateLimitPolicies.DocumentTemplates, limit, TimeSpan.FromHours(1)));
        });
    }
}

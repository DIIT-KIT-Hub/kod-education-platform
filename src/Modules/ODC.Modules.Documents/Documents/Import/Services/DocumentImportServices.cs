using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Import.Options;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// The services of the import of documents signed elsewhere.
/// </summary>
internal static class DocumentImportServices
{
    /// <summary>
    /// Registers the services, the settings and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDocumentImport(this IServiceCollection services)
    {
        services.AddOptions<ImportOptions>().BindConfiguration(ImportOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<DocumentImportLane>();
        services.AddSingleton<ImportLimits>();
        services.AddScoped<SignedDocumentImporter>();
        services.AddScoped<DocumentImports>();
        services.AddScoped<EuropeanChecks>();
        services.AddScoped<EuropeanReportFiles>();

        services.AddOptions<ImportRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<ImportRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(ImportRateLimitPolicies.DocumentImports, context => PersonRateLimits.Within(
                context,
                ImportRateLimitPolicies.DocumentImports,
                limits.DocumentImports,
                TimeSpan.FromHours(1)));
            options.AddPolicy(ImportRateLimitPolicies.DocumentImportChecks, context => PersonRateLimits.Within(
                context,
                ImportRateLimitPolicies.DocumentImportChecks,
                limits.DocumentImportChecks,
                TimeSpan.FromHours(1)));
        });
    }
}

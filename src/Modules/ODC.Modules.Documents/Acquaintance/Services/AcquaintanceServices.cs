using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Acquaintance.Options;
using ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;
using ODC.Modules.Documents.Acquaintance.Queries.PrintAcquaintanceSheet;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.PublicApi;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// The services of the acquaintance of many people with a document.
/// </summary>
internal static class AcquaintanceServices
{
    /// <summary>
    /// Registers the services, the options and the rate limit. The reminders are run by the service of the deadlines.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddAcquaintance(this IServiceCollection services)
    {
        services.AddScoped<AcquaintanceDesk>();
        services.AddScoped<AcquaintanceRecipients>();
        services.AddScoped<AcquaintanceRecorder>();
        services.AddScoped<AcquaintanceReminders>();
        services.AddSingleton<AcquaintanceStatements>();
        services.AddScoped<IAcquaintanceFacts, AcquaintanceFacts>();
        services.AddReportJob<ExportAcquaintanceQuery>("documents.acquaintance");
        services.AddReportJob<PrintAcquaintanceSheetQuery>("documents.acquaintance-sheet");
        services.AddScoped<IReportOrderCheck<ExportAcquaintanceQuery>, ExportAcquaintanceCheck>();
        services.AddScoped<IReportOrderCheck<PrintAcquaintanceSheetQuery>, PrintAcquaintanceSheetCheck>();

        services.AddOptions<AcquaintanceRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<AcquaintanceRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.DocumentAcquaintance;
            options.AddPolicy(AcquaintanceRateLimitPolicies.Acquaintance, context => PersonRateLimits.Within(context, AcquaintanceRateLimitPolicies.Acquaintance, limit, TimeSpan.FromHours(1)));
        });
    }
}

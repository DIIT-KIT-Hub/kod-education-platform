using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.CaseFiles.Queries.ExportCaseArchive;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The services of the cases: filing, retention, destruction, the archive package and the checks of the stored files.
/// </summary>
internal static class CaseFileServices
{
    /// <summary>
    /// Registers the services, the options and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddCaseFiles(this IServiceCollection services)
    {
        services.AddScoped<CaseFileDesk>();
        services.AddScoped<LegalHolds>();
        services.AddScoped<DestructionActDesk>();
        services.AddScoped<CaseArchive>();
        services.AddReportJob<ExportCaseArchiveQuery>("documents.case-archive", format: "Zip");
        services.AddScoped<IReportOrderCheck<ExportCaseArchiveQuery>, ExportCaseArchiveCheck>();

        services.AddOptions<CaseFileOptions>().BindConfiguration(CaseFileOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<DestructionSignal>();
        services.AddScoped<DocumentDestruction>();
        services.AddBackgroundWork<DestructionService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        // Every process tells of an act that stopped, so a worker that does not run is not what hides it.
        services.AddSingleton<DestructionAlerts>();
        services.AddHealthChecks().AddCheck<DestructionHealthCheck>("documents-destruction", tags: [HealthCheckTags.Ready]);

        services.AddOptions<LongTermOptions>().BindConfiguration(LongTermOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddScoped<DocumentIntegrity>();
        services.AddSingleton<IntegrityAlerts>();
        services.AddBackgroundWork<CaseFileIntegrityService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        // The alerts of a finished round are in the memory of the process that checks the files (for an organization whose
        // round it has not finished the check asks the database), so only its readiness tells them.
        if (services.FindProcessRole().RunsBackgroundWork)
        {
            services.AddHealthChecks().AddCheck<IntegrityHealthCheck>("documents-integrity", tags: [HealthCheckTags.Ready]);
        }

        services.AddPreservation();

        services.AddOptions<CaseFileRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<CaseFileRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            AddHourly(options, CaseFileRateLimitPolicies.CaseFiles, limits.CaseFiles);
            AddHourly(options, CaseFileRateLimitPolicies.DocumentFilings, limits.DocumentFilings);
            AddHourly(options, CaseFileRateLimitPolicies.DestructionActs, limits.DestructionActs);
        });
    }

    /// <summary>
    /// Adds a limit per person and hour.
    /// </summary>
    /// <param name="options">The rate limiter.</param>
    /// <param name="policy">The name of the policy.</param>
    /// <param name="limit">The limit.</param>
    private static void AddHourly(RateLimiterOptions options, string policy, int limit)
        => options.AddPolicy(policy, context => PersonRateLimits.Within(context, policy, limit, TimeSpan.FromHours(1)));
}

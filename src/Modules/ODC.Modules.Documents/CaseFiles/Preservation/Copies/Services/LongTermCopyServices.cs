using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Platform.Modules;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// The services of the long-term copies.
/// </summary>
internal static class LongTermCopyServices
{
    /// <summary>
    /// Registers the services and the options.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddLongTermCopies(this IServiceCollection services)
    {
        services.AddOptions<LongTermCopyOptions>().BindConfiguration(LongTermCopyOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<LongTermCopyOptions>, LongTermCopySettings>();
        services.AddScoped<ILongTermCopyBuilder, PadesCopyBuilder>();
        services.AddScoped<ILongTermCopyBuilder, CadesCopyBuilder>();
        services.AddScoped<ILongTermCopyBuilder, XadesCopyBuilder>();
        services.AddScoped<CadesCopyFile>();
        services.AddScoped<XadesCopyFile>();
        services.AddScoped<ILongTermCopyBuilder>(static provider => ActivatorUtilities.CreateInstance<AsicCopyBuilder>(provider, provider.GetRequiredService<XadesCopyFile>()));
        services.AddScoped<ILongTermCopyBuilder>(static provider => ActivatorUtilities.CreateInstance<AsicCopyBuilder>(provider, provider.GetRequiredService<CadesCopyFile>()));
        services.AddScoped<LongTermCopyGathering>();
        services.AddScoped<LongTermCopySchedule>();
        services.AddScoped<LongTermCopyStamper>();
        services.AddSingleton<LongTermCopyAlerts>();
        services.AddBackgroundWork<LongTermCopyService>(WorkPlace.Worker, DuringMaintenance.Pauses);
        services.AddHealthChecks().AddCheck<LongTermCopyHealthCheck>("documents-long-term-copies", tags: [HealthCheckTags.Ready]);
    }
}

using ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Modules.Documents.Documents.Seals.Services;

/// <summary>
/// The services of the electronic seal of an organization.
/// </summary>
internal static class SealServices
{
    /// <summary>
    /// Registers who keeps the seal and which step of a route a person takes with a key.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddSeals(this IServiceCollection services)
    {
        services.AddScoped<SealKeepers>();
        services.AddScoped<SigningSteps>();
        services.AddScoped<SealJournal>();
        services.AddReportJob<ExportSealUsesQuery>("documents.seals");
    }
}

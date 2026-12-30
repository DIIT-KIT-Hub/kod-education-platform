using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Registers what answers the exports: only a process that answers requests needs it.
/// </summary>
public static class ReportDeskServices
{
    /// <summary>
    /// Adds the desk of the exports.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddReportDesk(this IServiceCollection services) => services.AddScoped<IReportDesk, ReportDesk>();
}

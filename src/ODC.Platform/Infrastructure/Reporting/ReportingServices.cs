using Microsoft.Extensions.DependencyInjection.Extensions;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Registers the report service.
/// </summary>
internal static class ReportingServices
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the service, the lane of this process and the helpers of a unit of work.
        /// </summary>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddReporting()
        {
            services.AddMetrics();
            services.TryAddSingleton<OdcMetrics>();
            services.TryAddSingleton<ReportLane>(static _ => new ReportLane());
            services.TryAddSingleton<ReportFileLimits>(static _ => new ReportFileLimits());
            services.TryAddSingleton<ReportSpools>();
            services.TryAddScoped<ReportLimits>();
            services.TryAddScoped<ReportExports>();
            services.TryAddScoped<IReportWriter, ReportWriter>();
            return services;
        }
    }
}

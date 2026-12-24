using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Scanning;

namespace ODC.Web.Hosting;

/// <summary>
/// The malware scanner of the uploads (<c>/health/ready</c>): degraded while a configured one does not answer, since
/// uploads are refused then, or stored without a scan (<c>Storage:Antivirus:WhenUnavailable</c>). The readiness itself is
/// worked out once in a few seconds (<see cref="ReadinessReport"/>), so the scanner is not asked more often.
/// </summary>
/// <param name="scanner">The scanner.</param>
internal sealed class AntivirusHealthCheck(IFileScanner scanner) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => !scanner.IsConfigured || await scanner.IsAvailableAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The malware scanner does not answer: uploads are not scanned.");
}

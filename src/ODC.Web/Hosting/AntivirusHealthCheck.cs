using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Scanning;

namespace ODC.Web.Hosting;

/// <summary>
/// The malware scanner of the uploads (<c>/health/ready</c>): degraded while a configured one does not answer, since
/// uploads are refused then, or stored without a scan (<c>Storage:Antivirus:WhenUnavailable</c>), and while its signatures
/// are old or their age is unknown (<see cref="SignatureAge"/>), which refuses nothing. The readiness itself is
/// worked out once in a few seconds (<see cref="ReadinessReport"/>), so the scanner is not asked more often.
/// </summary>
/// <param name="scanner">The scanner.</param>
/// <param name="signatures">What is known of its signatures.</param>
internal sealed class AntivirusHealthCheck(IFileScanner scanner, SignatureAge signatures) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!scanner.IsConfigured)
        {
            return HealthCheckResult.Healthy();
        }

        if (!await scanner.IsAvailableAsync(cancellationToken))
        {
            return HealthCheckResult.Degraded("The malware scanner does not answer: uploads are not scanned.");
        }

        return signatures.Problem switch
        {
            SignatureProblem.Old => HealthCheckResult.Degraded("The signatures of the malware scanner are older than Storage:Antivirus:MaxSignatureAgeDays: new malware passes the scan."),
            SignatureProblem.Unknown => HealthCheckResult.Degraded("The malware scanner does not tell the age of its signatures."),
            _ => HealthCheckResult.Healthy(),
        };
    }
}

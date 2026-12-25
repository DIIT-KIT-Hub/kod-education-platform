using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// The readiness is degraded while evidence records wait for a renewal longer than the settings allow: past the end of the
/// authority's certificate a renewal proves nothing any more. Only the stamping fills <see cref="EvidenceAlerts"/>, so
/// nothing is told while it is off.
/// </summary>
/// <param name="alerts">The late renewals.</param>
internal sealed class EvidenceHealthCheck(EvidenceAlerts alerts) : IHealthCheck
{
    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(alerts.Total == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The renewal of evidence records of closed cases is overdue (casefiles.evidence-failed in the audit trail, the log)."));
}

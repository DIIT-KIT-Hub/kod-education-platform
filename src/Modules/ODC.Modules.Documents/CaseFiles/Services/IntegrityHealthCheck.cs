using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The readiness is degraded while a stored file of a document is lost or changed and nobody acknowledged it.
/// </summary>
/// <param name="alerts">The failed checks.</param>
internal sealed class IntegrityHealthCheck(IntegrityAlerts alerts) : IHealthCheck
{
    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(alerts.Total == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("A stored file of a document is lost or changed (documents.integrity-failed in the audit trail)."));
}

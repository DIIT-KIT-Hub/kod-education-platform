using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// The European validation service (<c>/health/ready</c>), registered only when one is configured: degraded while it does not
/// answer or has no current trusted lists. Documents are imported meanwhile, without that check.
/// </summary>
/// <param name="validator">The client of the service.</param>
internal sealed class EuropeanValidationHealthCheck(RemoteEuropeanValidator validator) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => await validator.IsReadyAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The European validation service does not answer or has no current trusted lists: documents are imported without its check.");
}

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// The processing service (<c>/health/ready</c>), registered only when one is configured: degraded while it does not answer,
/// since no image is taken and no PDF is made then, while everything else works.
/// </summary>
/// <param name="client">The client of the service.</param>
internal sealed class ProcessingHealthCheck(ProcessingClient client) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => await client.IsAliveAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The processing service does not answer: images are refused and no PDF is made of a template.");
}

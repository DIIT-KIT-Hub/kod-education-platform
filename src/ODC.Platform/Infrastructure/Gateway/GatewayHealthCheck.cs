using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Platform.Infrastructure.Gateway;

/// <summary>
/// The notification gateway (<c>/health/ready</c>), registered only when one is configured: degraded while it does not answer,
/// since nobody is told anything in a messenger then, while everything else works. A messenger that is down degrades nothing.
/// </summary>
/// <param name="client">The client of the gateway.</param>
internal sealed class GatewayHealthCheck(GatewayClient client) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => await client.IsAliveAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The notification gateway does not answer: the notifications for messengers wait.");
}

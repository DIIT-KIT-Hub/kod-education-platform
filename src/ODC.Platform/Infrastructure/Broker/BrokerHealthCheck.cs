using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// The broker (<c>/health/ready</c>, registered only when one is configured): degraded while this process is not
/// connected to it or could not publish a pointer within the last minute. The cabinet goes on without it, slower: what
/// the requests wrote is delivered by the sweep.
/// </summary>
/// <param name="outgoing">The state of the connection.</param>
internal sealed class BrokerHealthCheck(BrokerOutgoing outgoing) : IHealthCheck
{
    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!outgoing.IsConnected)
        {
            return Task.FromResult(HealthCheckResult.Degraded("The broker (Broker:Host) is not connected."));
        }

        return Task.FromResult(outgoing.FailedRecently
            ? HealthCheckResult.Degraded("The broker did not take a pointer to the outbox within the last minute.")
            : HealthCheckResult.Healthy());
    }
}

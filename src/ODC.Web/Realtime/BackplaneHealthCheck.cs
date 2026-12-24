using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Web.Realtime;

/// <summary>
/// The backplane of the live messages (<c>/health/ready</c>, registered only when one is configured): degraded while this
/// server is not connected to it, since people on the other servers then get no message sent here until they read the page
/// again. The answer is kept for a few seconds (the check is a singleton).
/// </summary>
/// <param name="backplane">The connection.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class BackplaneHealthCheck(IBackplaneConnection backplane, TimeProvider timeProvider) : IHealthCheck
{
    /// <summary>
    /// How long an answer is kept.
    /// </summary>
    internal static readonly TimeSpan Keep = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How long a probe waits for a connection being made.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Guards the kept answer.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The kept answer and when it was taken.
    /// </summary>
    private (bool Connected, DateTimeOffset At)? _last;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => await IsConnectedAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The backplane of the live messages (Realtime:Redis) is not connected.");

    /// <summary>
    /// Asks the connection, at most once in <see cref="Keep"/>.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> while it is connected.</returns>
    private async Task<bool> IsConnectedAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_last is { } last && now - last.At < Keep)
            {
                return last.Connected;
            }
        }

        bool connected;
        try
        {
            connected = await backplane.IsConnectedAsync(cancellationToken).WaitAsync(LongestWait, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Still being made, or refused at once (a wrong password, TLS): SignalR logs why.
            connected = false;
        }

        lock (_gate)
        {
            _last = (connected, now);
        }

        return connected;
    }
}

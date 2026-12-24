using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Web.Hosting;

/// <summary>
/// The signing key of the tokens (<c>/health/ready</c>): degraded while a key in hardware makes no signature, since nobody
/// can sign in then and no session is renewed. The answer is kept for a minute (the check is a singleton), so the probes
/// do not take the hardware's time from the sign-ins. Why it does not sign is in the log.
/// </summary>
/// <param name="key">The signing key.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class JwtKeyHealthCheck(JwtSigningKey key, TimeProvider timeProvider) : IHealthCheck
{
    /// <summary>
    /// How long an answer is kept.
    /// </summary>
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long a probe waits for the hardware.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Guards the kept answer.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The kept answer and when it was taken.
    /// </summary>
    private (bool Signs, DateTimeOffset At)? _last;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => await CanSignAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The hardware that holds the signing key of the tokens makes no signature.");

    /// <summary>
    /// Asks the key to sign, at most once a minute.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private async Task<bool> CanSignAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_last is { } last && now - last.At < Keep)
            {
                return last.Signs;
            }
        }

        bool signs;
        try
        {
            // On another thread: the hardware may hold it for as long as it does not answer.
            signs = await Task.Run(key.CanSign, cancellationToken).WaitAsync(LongestWait, cancellationToken);
        }
        catch (TimeoutException)
        {
            signs = false;
        }

        lock (_gate)
        {
            _last = (signs, now);
        }

        return signs;
    }
}

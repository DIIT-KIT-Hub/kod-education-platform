using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Modules;

namespace ODC.Web.Hosting;

/// <summary>
/// The answer of <c>/health/ready</c>, kept for some seconds and worked out by one request at a time (audit RATE-03): the
/// address is open to anybody and its checks ask the master database, so a flood of it must not become a flood of queries.
/// </summary>
/// <param name="checks">Runs the checks.</param>
/// <param name="time">The clock.</param>
internal sealed class ReadinessReport(HealthCheckService checks, TimeProvider time) : IDisposable
{
    /// <summary>
    /// How long an answer is kept.
    /// </summary>
    public static readonly TimeSpan Kept = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The longest the checks may take: they serve every request that waits, so no request's own end stops them.
    /// </summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Lets one request at a time run the checks.
    /// </summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>
    /// The last answer.
    /// </summary>
    private Answer? _last;

    /// <summary>
    /// Gets the status of the cabinet.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait of this request.</param>
    /// <returns>The status, at most <see cref="Kept"/> old.</returns>
    public async Task<HealthStatus> GetAsync(CancellationToken cancellationToken)
    {
        if (Fresh() is { } kept)
        {
            return kept;
        }

        await _turn.WaitAsync(cancellationToken);
        try
        {
            // Another request may have worked it out while this one waited.
            if (Fresh() is { } worked)
            {
                return worked;
            }

            using var limit = new CancellationTokenSource(Limit);
            HealthStatus status;
            try
            {
                status = (await checks.CheckHealthAsync(static check => check.Tags.Contains(HealthCheckTags.Ready), limit.Token)).Status;
            }
            catch (OperationCanceledException) when (limit.IsCancellationRequested)
            {
                status = HealthStatus.Unhealthy;
            }

            _last = new Answer(status, time.GetTimestamp());
            return status;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _turn.Dispose();

    /// <summary>
    /// The kept answer while it is new enough.
    /// </summary>
    /// <returns>The status, or null.</returns>
    private HealthStatus? Fresh() => Volatile.Read(ref _last) is { } last && time.GetElapsedTime(last.At) < Kept ? last.Status : null;

    /// <summary>
    /// An answer.
    /// </summary>
    /// <param name="Status">The status.</param>
    /// <param name="At">When it was worked out (a timestamp of the clock).</param>
    private sealed record Answer(HealthStatus Status, long At);
}

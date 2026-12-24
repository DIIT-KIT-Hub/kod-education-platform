namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// Wakes <see cref="BackupService"/> of this server when a request queued a backup. The queue itself is
/// <c>backup_runs</c>, so a server that stops loses nothing.
/// </summary>
public sealed class BackupQueue : IDisposable
{
    /// <summary>
    /// Released once per signal the work has not taken yet (at most one is kept).
    /// </summary>
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>
    /// Asks for a round at once.
    /// </summary>
    public void Signal()
    {
        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // A round is already asked for.
        }
    }

    /// <summary>
    /// Waits for a signal or the end of the period.
    /// </summary>
    /// <param name="period">The longest wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether a signal came.</returns>
    public Task<bool> WaitAsync(TimeSpan period, CancellationToken cancellationToken) => _signal.WaitAsync(period, cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _signal.Dispose();
}

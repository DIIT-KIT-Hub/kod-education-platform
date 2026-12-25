using ODC.Platform.Infrastructure.Broker;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// Wakes <see cref="BackupService"/> of this server — and, with a broker, that of the other processes — when a request
/// queued a backup. The queue itself is <c>backup_runs</c>, so a server that stops loses nothing.
/// </summary>
public sealed class BackupQueue : IDisposable
{
    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The signals of the other processes, or none.
    /// </summary>
    private readonly IDisposable? _subscription;

    /// <summary>
    /// Released once per signal the work has not taken yet (at most one is kept).
    /// </summary>
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="BackupQueue"/> class.
    /// </summary>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public BackupQueue(ISignals? signals = null)
    {
        _signals = signals;
        _subscription = signals?.Subscribe(SignalNames.BackupRequested, _ => SignalHere());
    }

    /// <summary>
    /// Asks for a round at once.
    /// </summary>
    public void Signal()
    {
        SignalHere();
        _signals?.Publish(SignalNames.BackupRequested);
    }

    /// <summary>
    /// Waits for a signal or the end of the period.
    /// </summary>
    /// <param name="period">The longest wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether a signal came.</returns>
    public Task<bool> WaitAsync(TimeSpan period, CancellationToken cancellationToken) => _signal.WaitAsync(period, cancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        _subscription?.Dispose();
        _signal.Dispose();
    }

    /// <summary>
    /// Wakes the work of this process alone.
    /// </summary>
    private void SignalHere()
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
}

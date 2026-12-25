using ODC.Platform.Infrastructure.Broker;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Wakes the background work of creations (<see cref="OrganizationCreationService"/>) when a request registered a new
/// organization, so the creation starts at once rather than at the next round. Signals while the work runs are folded
/// into one more round. With a broker the signal also wakes the process that does the background work.
/// </summary>
public sealed class OrganizationCreationQueue : IDisposable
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
    /// Released once per signal that the work has not taken yet (at most one is kept).
    /// </summary>
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationCreationQueue"/> class.
    /// </summary>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public OrganizationCreationQueue(ISignals? signals = null)
    {
        _signals = signals;
        _subscription = signals?.Subscribe(SignalNames.CreationQueued, _ => SignalHere());
    }

    /// <summary>
    /// Asks for a round of the background work.
    /// </summary>
    public void Signal()
    {
        SignalHere();
        _signals?.Publish(SignalNames.CreationQueued);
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

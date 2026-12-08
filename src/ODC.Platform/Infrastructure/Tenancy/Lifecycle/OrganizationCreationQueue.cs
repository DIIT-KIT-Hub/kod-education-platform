namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Wakes the background work of creations (<see cref="OrganizationCreationService"/>) when a request registered a new
/// organization, so the creation starts at once rather than at the next round. Signals while the work runs are folded
/// into one more round.
/// </summary>
public sealed class OrganizationCreationQueue : IDisposable
{
    /// <summary>
    /// Released once per signal that the work has not taken yet (at most one is kept).
    /// </summary>
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>
    /// Asks for a round of the background work.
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

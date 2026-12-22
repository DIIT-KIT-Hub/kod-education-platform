namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A lane of the server for work that holds uploads in memory and verifies signatures: a bounded number of turns at
/// once, whoever asks, so the memory and the processors it takes are bounded. A request waits for its turn without
/// holding a thread, before it reads anything, and is refused for now when none comes in time.
/// </summary>
/// <param name="turns">How many turns there are.</param>
/// <param name="wait">How long a request waits for one.</param>
internal abstract class SigningLane(int turns, TimeSpan wait) : IDisposable
{
    /// <summary>
    /// The error code of a request that got no turn in time.
    /// </summary>
    public const string BusyCode = "signing_busy";

    /// <summary>
    /// The turns.
    /// </summary>
    private readonly SemaphoreSlim _lane = new(turns, turns);

    /// <summary>
    /// Gets how many turns are free now (for the tests).
    /// </summary>
    internal int Free => _lane.CurrentCount;

    /// <summary>
    /// Waits for a turn.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The turn (dispose it to give it back), or <see langword="null"/> when none came in time.</returns>
    public async Task<IDisposable?> EnterAsync(CancellationToken cancellationToken)
        => await _lane.WaitAsync(wait, cancellationToken) ? new Turn(_lane) : null;

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases the turns.
    /// </summary>
    /// <param name="disposing">Whether it is disposed of.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lane.Dispose();
        }
    }

    /// <summary>
    /// A turn of the lane, given back once.
    /// </summary>
    /// <param name="lane">The lane.</param>
    private sealed class Turn(SemaphoreSlim lane) : IDisposable
    {
        /// <summary>
        /// Whether it was given back.
        /// </summary>
        private int _released;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                lane.Release();
            }
        }
    }
}

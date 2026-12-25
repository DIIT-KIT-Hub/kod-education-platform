namespace ODC.Processing.Core.Lanes;

/// <summary>
/// Bounds the work of one kind: how many pieces are done at once, how many more may wait and for how long. Whoever waits
/// holds no thread and is expected to have read nothing yet, so the lane bounds the memory of the uploads as well as the
/// processors.
/// </summary>
public sealed class WorkLane : IDisposable
{
    /// <summary>
    /// The turns.
    /// </summary>
    private readonly SemaphoreSlim _turns;

    /// <summary>
    /// The most pieces inside, working and waiting together.
    /// </summary>
    private readonly long _most;

    /// <summary>
    /// How long one waits.
    /// </summary>
    private readonly TimeSpan _wait;

    /// <summary>
    /// How many are inside now.
    /// </summary>
    private long _inside;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkLane"/> class.
    /// </summary>
    /// <param name="places">How many work at once.</param>
    /// <param name="waiting">How many more may wait.</param>
    /// <param name="wait">How long each of them waits at most.</param>
    public WorkLane(int places, int waiting, TimeSpan wait)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        ArgumentOutOfRangeException.ThrowIfNegative(waiting);
        _turns = new SemaphoreSlim(places, places);
        _most = (long)places + waiting;
        _wait = wait;
    }

    /// <summary>
    /// Waits for a turn.
    /// </summary>
    /// <param name="cancellationToken">Gives the place in the line up.</param>
    /// <returns>The turn (dispose it to give it back), or <see langword="null"/> when the line is full or none came in time.</returns>
    public async Task<IDisposable?> EnterAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _inside) > _most)
        {
            _ = Interlocked.Decrement(ref _inside);
            return null;
        }

        var entered = false;
        try
        {
            entered = await _turns.WaitAsync(_wait, cancellationToken);
            return entered ? new Turn(this) : null;
        }
        finally
        {
            if (!entered)
            {
                _ = Interlocked.Decrement(ref _inside);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _turns.Dispose();

    /// <summary>
    /// Takes a turn back.
    /// </summary>
    private void Leave()
    {
        _ = Interlocked.Decrement(ref _inside);
        _ = _turns.Release();
    }

    /// <summary>
    /// A turn of the lane, given back once.
    /// </summary>
    /// <param name="lane">The lane.</param>
    private sealed class Turn(WorkLane lane) : IDisposable
    {
        /// <summary>
        /// Whether it was given back (1).
        /// </summary>
        private int _released;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                lane.Leave();
            }
        }
    }
}

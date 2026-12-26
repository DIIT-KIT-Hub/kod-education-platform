namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The outbox counts of the dispatcher's last round over every database (singleton), for the health check, and the events
/// this process lost because it could not write them at all.
/// </summary>
public sealed class OutboxStatus
{
    /// <summary>
    /// How long a loss keeps the readiness degraded: nothing brings the events back, so only the time ends it, and a day
    /// is enough for a monitor and an operator to notice.
    /// </summary>
    public static readonly TimeSpan AlertWindow = TimeSpan.FromDays(1);

    /// <summary>
    /// Guards the losses.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The losses of the last <see cref="AlertWindow"/>.
    /// </summary>
    private readonly Queue<(DateTimeOffset At, int Count)> _lost = new();

    /// <summary>
    /// The messages still waiting.
    /// </summary>
    private long _pending;

    /// <summary>
    /// The messages given up.
    /// </summary>
    private long _dead;

    /// <summary>
    /// Gets the messages still waiting after the last round.
    /// </summary>
    public long Pending => Interlocked.Read(ref _pending);

    /// <summary>
    /// Gets the messages given up (kept for 30 days).
    /// </summary>
    public long Dead => Interlocked.Read(ref _dead);

    /// <summary>
    /// Records the counts of a round.
    /// </summary>
    /// <param name="pending">The messages still waiting.</param>
    /// <param name="dead">The messages given up.</param>
    public void Record(long pending, long dead)
    {
        Interlocked.Exchange(ref _pending, pending);
        Interlocked.Exchange(ref _dead, dead);
    }

    /// <summary>
    /// Records events that could not be written to the outbox.
    /// </summary>
    /// <param name="at">The moment.</param>
    /// <param name="count">How many.</param>
    public void RecordLost(DateTimeOffset at, int count)
    {
        lock (_gate)
        {
            Forget(at);
            _lost.Enqueue((at, count));
        }
    }

    /// <summary>
    /// Counts the events this process lost within the last <see cref="AlertWindow"/>.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns>The events.</returns>
    public int CountLost(DateTimeOffset now)
    {
        lock (_gate)
        {
            Forget(now);
            return _lost.Sum(static l => l.Count);
        }
    }

    /// <summary>
    /// Forgets the losses older than the window.
    /// </summary>
    /// <param name="now">The moment.</param>
    private void Forget(DateTimeOffset now)
    {
        while (_lost.TryPeek(out var oldest) && now - oldest.At >= AlertWindow)
        {
            _lost.Dequeue();
        }
    }
}

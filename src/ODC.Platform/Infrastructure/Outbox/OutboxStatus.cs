namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The outbox counts of the dispatcher's last round over every database (singleton), for the health check.
/// </summary>
public sealed class OutboxStatus
{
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
}

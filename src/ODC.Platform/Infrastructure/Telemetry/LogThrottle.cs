namespace ODC.Platform.Infrastructure.Telemetry;

/// <summary>
/// Keeps what anybody can cause again and again — a rejected token, a refused request — from filling the log (audit
/// RATE-06): one line in an interval for each kind, with the number of times it happened since the line before.
/// </summary>
/// <param name="time">The clock.</param>
public sealed class LogThrottle(TimeProvider time)
{
    /// <summary>
    /// The usual interval between two lines of one kind.
    /// </summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Guards the counters.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The occurrences not logged yet and the moment of the last line, for each kind.
    /// </summary>
    private readonly Dictionary<string, (int Unlogged, DateTimeOffset LoggedAt)> _kinds = new(StringComparer.Ordinal);

    /// <summary>
    /// Counts an occurrence and tells whether to log it.
    /// </summary>
    /// <param name="kind">The kind: a constant of the code, never a value of a request (every kind is kept).</param>
    /// <param name="interval">The interval between two lines, or <see langword="null"/> for a minute.</param>
    /// <returns>The occurrences since the last line, this one among them, or <see langword="null"/> when nothing is logged
    /// now.</returns>
    public int? Count(string kind, TimeSpan? interval = null)
    {
        ArgumentNullException.ThrowIfNull(kind);
        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (_kinds.TryGetValue(kind, out var last) && now - last.LoggedAt < (interval ?? Interval))
            {
                _kinds[kind] = (last.Unlogged + 1, last.LoggedAt);
                return null;
            }

            _kinds[kind] = (0, now);
            return last.Unlogged + 1;
        }
    }
}

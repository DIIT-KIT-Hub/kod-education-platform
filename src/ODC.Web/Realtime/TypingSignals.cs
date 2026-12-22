namespace ODC.Web.Realtime;

/// <summary>
/// Lets a person tell a chat that they are typing once in two seconds, whatever the number of their connections (audit
/// RATE-07), and only a few chats in that time: every signal reads the members of the chat and goes to all of them.
/// </summary>
/// <param name="time">The clock.</param>
public sealed class TypingSignals(TimeProvider time)
{
    /// <summary>
    /// The chats one person may signal to within <see cref="Interval"/>: more than anybody types in at once.
    /// </summary>
    public const int MaxChats = 5;

    /// <summary>
    /// The number of people remembered at which those who stopped typing are forgotten.
    /// </summary>
    private const int CleanUpAt = 256;

    /// <summary>
    /// The shortest interval between two signals of one person to one chat.
    /// </summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Guards the signals.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The last signals of each person: the chat and the moment.
    /// </summary>
    private readonly Dictionary<Guid, List<(Guid Chat, long At)>> _people = [];

    /// <summary>
    /// The moment of the last clean-up.
    /// </summary>
    private long _cleanedAt = time.GetTimestamp();

    /// <summary>
    /// Counts a signal.
    /// </summary>
    /// <param name="person">The person who types.</param>
    /// <param name="chat">The chat.</param>
    /// <returns>Whether the signal goes on.</returns>
    public bool TryPass(Guid person, Guid chat)
    {
        var now = time.GetTimestamp();
        lock (_gate)
        {
            CleanUp(now);
            if (!_people.TryGetValue(person, out var signals))
            {
                _people[person] = signals = [];
            }

            signals.RemoveAll(s => IsOver(s.At, now));
            if (signals.Count >= MaxChats || signals.Exists(s => s.Chat == chat))
            {
                return false;
            }

            signals.Add((chat, now));
            return true;
        }
    }

    /// <summary>
    /// Forgets the people who stopped typing, at most once in an interval.
    /// </summary>
    /// <param name="now">The current moment.</param>
    private void CleanUp(long now)
    {
        if (_people.Count < CleanUpAt || !IsOver(_cleanedAt, now))
        {
            return;
        }

        _cleanedAt = now;
        foreach (var person in _people.Where(p => p.Value.TrueForAll(s => IsOver(s.At, now))).Select(static p => p.Key).ToList())
        {
            _people.Remove(person);
        }
    }

    /// <summary>
    /// Whether the interval after a moment is over.
    /// </summary>
    /// <param name="at">The moment.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The result.</returns>
    private bool IsOver(long at, long now) => time.GetElapsedTime(at, now) >= Interval;
}

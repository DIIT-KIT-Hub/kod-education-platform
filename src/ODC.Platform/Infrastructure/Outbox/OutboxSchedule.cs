using System.Collections.Concurrent;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// When the outbox of each database may next have a message due, as far as this server knows (singleton): a save that
/// wrote messages expects them due after <see cref="OutboxMessage.Grace"/>, a failed delivery at the message's next
/// attempt, and the dispatcher's visit of a database leaves the time of its next waiting message. The dispatcher visits
/// only the databases whose time has come; its sweep (<see cref="OutboxDispatcher"/>) reads every database once a
/// minute and so learns of the messages other servers or an earlier process left. Hints are only an optimization:
/// losing one delays a message until the next sweep, never loses it.
/// </summary>
public sealed class OutboxSchedule
{
    /// <summary>
    /// The key of the master database (an organization's database is keyed by the organization's identifier).
    /// </summary>
    public static readonly Guid Master = Guid.Empty;

    /// <summary>
    /// The earliest moment a message may be due, by database.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _due = new();

    /// <summary>
    /// Expects a message of a database to be due at a moment (the earlier of this and what was expected stays).
    /// </summary>
    /// <param name="database">The database (<see cref="Master"/> or the organization's identifier).</param>
    /// <param name="at">When it may be due.</param>
    public void Expect(Guid database, DateTimeOffset at) => _due.AddOrUpdate(database, at, (_, known) => known <= at ? known : at);

    /// <summary>
    /// Takes the expectation of a database when its time has come (the visit that follows leaves the next one).
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="now">The current moment.</param>
    /// <returns><see langword="true"/> when the database is due for a visit.</returns>
    public bool TakeDue(Guid database, DateTimeOffset now)
    {
        if (!_due.TryGetValue(database, out var at) || at > now)
        {
            return false;
        }

        // Another expectation added meanwhile keeps its own (earlier or later) moment only if it changed the value.
        return _due.TryRemove(new KeyValuePair<Guid, DateTimeOffset>(database, at)) || TakeDue(database, now);
    }

    /// <summary>
    /// Gives the expected moment of a database, if any (for tests and the sweep).
    /// </summary>
    /// <param name="database">The database.</param>
    /// <returns>The moment, or <see langword="null"/>.</returns>
    public DateTimeOffset? ExpectedAt(Guid database) => _due.TryGetValue(database, out var at) ? at : null;
}

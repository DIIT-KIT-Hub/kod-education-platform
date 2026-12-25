using System.Collections.Concurrent;
using ODC.Platform.Infrastructure.Broker;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// When the outbox of each database may next have a message due, as far as this server knows (singleton): a save that
/// wrote messages expects them due after <see cref="OutboxMessage.Grace"/>, a failed delivery at the message's next
/// attempt, and the dispatcher's visit of a database leaves the time of its next waiting message. The dispatcher visits
/// only the databases whose time has come; its sweep (<see cref="OutboxDispatcher"/>) reads every database once a
/// minute and so learns of the messages other servers or an earlier process left. Hints are only an optimization:
/// losing one delays a message until the next sweep, never loses it. With a broker a save is announced to the other
/// processes too (<see cref="Announce"/>), whose dispatchers then visit the database after the grace.
/// </summary>
public sealed class OutboxSchedule
{
    /// <summary>
    /// The key of the master database (an organization's database is keyed by the organization's identifier).
    /// </summary>
    public static readonly Guid Master = Guid.Empty;

    /// <summary>
    /// The most databases another process may name: far above any cabinet, so forged signals do not fill the memory.
    /// </summary>
    private const int MaxDatabases = 10_000;

    /// <summary>
    /// The earliest moment a message may be due, by database.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _due = new();

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxSchedule"/> class.
    /// </summary>
    /// <param name="time">The clock (the system's without one).</param>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public OutboxSchedule(TimeProvider? time = null, ISignals? signals = null)
    {
        _signals = signals;
        var clock = time ?? TimeProvider.System;
        _ = signals?.Subscribe(SignalNames.OutboxDue, ids => ExpectFromOthers(ids, clock.GetUtcNow() + OutboxMessage.Grace));
    }

    /// <summary>
    /// Expects a message of a database to be due at a moment (the earlier of this and what was expected stays).
    /// </summary>
    /// <param name="database">The database (<see cref="Master"/> or the organization's identifier).</param>
    /// <param name="at">When it may be due.</param>
    public void Expect(Guid database, DateTimeOffset at) => _due.AddOrUpdate(database, at, (_, known) => known <= at ? known : at);

    /// <summary>
    /// Expects messages a save of this process has just written, and tells the other processes about them.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="at">When they may be due.</param>
    public void Announce(Guid database, DateTimeOffset at)
    {
        Expect(database, at);
        _signals?.Publish(SignalNames.OutboxDue, database);
    }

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

    /// <summary>
    /// Expects messages another process announced.
    /// </summary>
    /// <param name="databases">The databases it named.</param>
    /// <param name="at">When they may be due.</param>
    private void ExpectFromOthers(IReadOnlyList<Guid> databases, DateTimeOffset at)
    {
        foreach (var database in databases.TakeWhile(_ => _due.Count < MaxDatabases))
        {
            Expect(database, at);
        }
    }
}

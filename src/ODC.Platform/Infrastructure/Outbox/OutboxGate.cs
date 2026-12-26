using System.Collections.Concurrent;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// One delivery per database in this process. The advisory lock of a database's outbox belongs to a session, so whoever
/// waits for it holds a connection of that database's pool; the pointers of a busy organization — eight at once — took
/// every connection of its pool while they waited, and the delivery that held the lock found none for its handlers (found
/// live in the stack: the worker delivered a message a minute). Here the wait costs no connection: only the delivery
/// whose turn it is opens one, and the advisory lock is left to decide between the processes.
/// </summary>
/// <param name="time">The clock a wait is measured by.</param>
public sealed class OutboxGate(TimeProvider? time = null)
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>
    /// The turn of each database, by its key in the schedule. The databases are the registry's, so the table stays small.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _turns = new();

    /// <summary>
    /// Takes the turn of a database when it is free.
    /// </summary>
    /// <param name="database">The database (<see cref="OutboxSchedule.Master"/> for the master).</param>
    /// <returns>The turn, given back when disposed, or <see langword="null"/> while another delivery of this process has
    /// it.</returns>
    public IDisposable? TryEnter(Guid database)
    {
        var turn = TurnOf(database);
        return turn.Wait(TimeSpan.Zero) ? new Turn(turn) : null;
    }

    /// <summary>
    /// Waits for the turn of a database.
    /// </summary>
    /// <param name="database">The database (<see cref="OutboxSchedule.Master"/> for the master).</param>
    /// <param name="wait">The longest wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The turn, given back when disposed, or <see langword="null"/> when it stayed taken that long.</returns>
    public async Task<IDisposable?> EnterAsync(Guid database, TimeSpan wait, CancellationToken cancellationToken)
    {
        var turn = TurnOf(database);

        // A wait that ends by its time is cancelled, so it never takes a turn nobody would give back.
        using var limit = new CancellationTokenSource(wait, _time);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            await turn.WaitAsync(both.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        return new Turn(turn);
    }

    /// <summary>
    /// Finds the turn of a database.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <returns>Its turn.</returns>
    private SemaphoreSlim TurnOf(Guid database) => _turns.GetOrAdd(database, static _ => new SemaphoreSlim(1, 1));

    /// <summary>
    /// A turn that is given back once.
    /// </summary>
    /// <param name="turn">The database's turn.</param>
    private sealed class Turn(SemaphoreSlim turn) : IDisposable
    {
        /// <summary>
        /// The turn, until it is given back.
        /// </summary>
        private SemaphoreSlim? _turn = turn;

        /// <inheritdoc />
        public void Dispose() => Interlocked.Exchange(ref _turn, null)?.Release();
    }
}

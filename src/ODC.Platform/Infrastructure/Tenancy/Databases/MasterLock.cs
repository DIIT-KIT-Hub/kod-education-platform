using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// A held advisory lock of the master database (<see cref="MasterLocks"/>): the session that holds it, released when it is
/// disposed. The lock is only as safe as its session (review R5-W02): a session the server ended (an idle timeout, an
/// operator's <c>pg_terminate_backend</c>, a firewall or pooler that cut the connection) took the lock with it, and another
/// holder may be at work. Before every step that cannot be undone (dropping or replacing a database, moving folders,
/// committing an archive) the holder calls <see cref="EnsureHeldAsync"/>, which asks the server on the same session.
/// </summary>
public sealed class MasterLock : IAsyncDisposable
{
    /// <summary>
    /// Whether this session holds the advisory lock of the key (the 64-bit form: <c>classid</c> the high half,
    /// <c>objid</c> the low half, <c>objsubid</c> 1).
    /// </summary>
    private const string Held = """
        SELECT EXISTS (
            SELECT 1 FROM pg_locks
            WHERE locktype = 'advisory' AND pid = pg_backend_pid() AND granted AND objsubid = 1
              AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@key, 0))
        """;

    /// <summary>
    /// The session holding the lock.
    /// </summary>
    private readonly NpgsqlConnection _connection;

    /// <summary>
    /// Initializes a new instance of the <see cref="MasterLock"/> class.
    /// </summary>
    /// <param name="connection">The session that took the lock.</param>
    /// <param name="key">The name of the lock.</param>
    internal MasterLock(NpgsqlConnection connection, string key)
    {
        _connection = connection;
        Key = key;
    }

    /// <summary>
    /// Gets the name of the lock.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets the server's process of the session (the tests end it to show a lost lock stops the work).
    /// </summary>
    public int ProcessId => _connection.ProcessID;

    /// <summary>
    /// Confirms on the lock's own session that the lock is still held (review R5-W02).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When the session ended or no longer holds the lock: the work must
    /// stop before its next step, another holder may be at work.</exception>
    public async Task EnsureHeldAsync(CancellationToken cancellationToken)
    {
        bool held;
        try
        {
            await using var command = new NpgsqlCommand(Held, _connection);
            command.Parameters.AddWithValue("key", Key);
            held = await command.ExecuteScalarAsync(cancellationToken) is true;
        }
        catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException && !cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException(LostMessage(), exception);
        }

        if (!held)
        {
            throw new InvalidOperationException(LostMessage());
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    /// <summary>
    /// Reads the server's version on the lock's session (<c>server_version_num</c>: the start refuses a server older than
    /// PostgreSQL 16, review R5-N10).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The version number, e.g. 160004.</returns>
    internal async Task<int> GetServerVersionAsync(CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT current_setting('server_version_num')::int", _connection);
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>
    /// The explanation of a lost lock.
    /// </summary>
    /// <returns>The message.</returns>
    private string LostMessage()
        => $"The lock {Key} of the master database was lost (its session ended: an idle timeout, a terminated backend or a dropped connection), so another operation may be at work: the work stopped before its next step that cannot be undone. Run it again (docs/DEPLOYMENT.md: do not set idle_session_timeout for the cabinet's roles).";
}

using System.Text.RegularExpressions;
using Npgsql;

namespace ODC.Testing.Databases;

/// <summary>
/// A run of a test project on the server. Every run drops the databases it made itself; what one that was cut off (a
/// closed terminal, a stopped debugger) left behind goes with the last run to end. Each run holds a shared advisory lock
/// from its beginning to its end, so whoever gets the lock alone knows that no database of the tests is in use, and a run
/// that begins meanwhile waits until the server is clean.
/// </summary>
internal sealed partial class TestRun : IAsyncDisposable
{
    /// <summary>
    /// The key of the advisory lock of the runs (the slots of <see cref="PostgresServer"/> have a key of two numbers, which
    /// never meets this one).
    /// </summary>
    private const long LockKey = 0x0D_C7E5_0000;

    /// <summary>
    /// The seconds a command may take: the wait for another run that cleans the server, and a drop on a busy one.
    /// </summary>
    private const int CommandTimeoutSeconds = 300;

    /// <summary>
    /// The session that holds the lock (on the database <c>postgres</c>, outside every pool: closing it releases the lock).
    /// </summary>
    private readonly NpgsqlConnection _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestRun"/> class.
    /// </summary>
    /// <param name="session">The session that holds the lock.</param>
    private TestRun(NpgsqlConnection session) => _session = session;

    /// <summary>
    /// Begins a run.
    /// </summary>
    /// <param name="configured">The connection string of the server.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The run, or null when the server does not answer (the tests that need it say so themselves).</returns>
    public static async Task<TestRun?> BeginAsync(string configured, CancellationToken cancellationToken)
    {
        var session = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(configured) { Database = "postgres", Pooling = false, CommandTimeout = CommandTimeoutSeconds }.ConnectionString);
        try
        {
            await session.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT pg_advisory_lock_shared(@key)", session);
            command.Parameters.AddWithValue("key", LockKey);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new TestRun(session);
        }
        catch (NpgsqlException)
        {
            await session.DisposeAsync();
            return null;
        }
    }

    /// <summary>
    /// Whether a database belongs to the tests: a slot of the pool (<c>odc_tests_3</c>, <c>odc_tests_3_org</c>), a host of the
    /// integration tests with its organizations (<c>odc_it_&lt;guid&gt;…</c>) or one a test of the roles made (<c>odc_t_…</c>),
    /// with the ones a restore of an organization works with (<c>…$rst</c>, <c>…$old</c>).
    /// The cabinet's own (<c>odc</c>, <c>odc_org_…</c>), the end-to-end tests' (<c>odc_e2e…</c>: their server drops them) and
    /// other projects' never do.
    /// </summary>
    /// <param name="name">The database's name.</param>
    /// <returns>Whether it does.</returns>
    public static bool OwnsDatabase(string name) => DatabasePattern().IsMatch(name);

    /// <summary>
    /// Whether a role belongs to the tests: those of their databases and the accounts single tests make.
    /// </summary>
    /// <param name="name">The role's name.</param>
    /// <returns>Whether it does.</returns>
    public static bool OwnsRole(string name) => RolePattern().IsMatch(name);

    /// <summary>
    /// Ends the run: when no other one is under way, whatever databases and roles of the tests are still there are dropped.
    /// </summary>
    /// <returns>A task that completes when the session is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        await using (_session)
        {
            try
            {
                // First its own shared lock, then the exclusive one: of two runs ending at once the later gets it.
                await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock_shared(@key)", _session);
                command.Parameters.AddWithValue("key", LockKey);
                await command.ExecuteNonQueryAsync(CancellationToken.None);
                command.CommandText = "SELECT pg_try_advisory_lock(@key)";
                if (await command.ExecuteScalarAsync(CancellationToken.None) is true)
                {
                    await CleanAsync();
                }
            }
            catch (NpgsqlException)
            {
                // The server went away: the next run to end cleans it.
            }
        }
    }

    /// <summary>
    /// Runs a step the server may refuse.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>A task.</returns>
    private static async Task TryAsync(Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (PostgresException)
        {
            // Another account's, or still in use: the next run to end tries it again.
        }
    }

    /// <summary>
    /// The names of the tests' databases.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^odc_(tests_[0-9]+(_org(_[a-z0-9_]+(\\$(rst|old))?)?)?|it_[0-9a-f]{32}(_[a-z0-9_]+(\\$(rst|old))?)?|t_[a-z0-9_]+(\\$(rst|old))?)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DatabasePattern();

    /// <summary>
    /// The names of the tests' roles.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^odc_(tests_writer_[0-9a-f]+|it_[0-9a-f]{32}_[a-z0-9_]+|t_[a-z0-9_]+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RolePattern();

    /// <summary>
    /// Drops every database and role of the tests. One that cannot be dropped now stays for the next run and keeps none of
    /// the others.
    /// </summary>
    /// <returns>A task that completes when each was tried.</returns>
    private async Task CleanAsync()
    {
        // The account that creates a role administers it without having its privileges (PostgreSQL 16+), which dropping a
        // database the role owns needs.
        var roles = await NamesAsync("SELECT rolname FROM pg_roles", OwnsRole);
        foreach (var role in roles)
        {
            await TryAsync(() => ExecuteAsync($"GRANT \"{role}\" TO CURRENT_USER WITH INHERIT TRUE, SET TRUE"));
        }

        foreach (var database in await NamesAsync("SELECT datname FROM pg_database", OwnsDatabase))
        {
            await TryAsync(() => TestDatabases.DropAsync(_session, database, CancellationToken.None));
        }

        foreach (var role in roles)
        {
            await TryAsync(() => ExecuteAsync($"DROP ROLE IF EXISTS \"{role}\""));
        }
    }

    /// <summary>
    /// Reads names from the server's catalogs and keeps those of the tests.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="ours">Whether a name belongs to the tests.</param>
    /// <returns>The names.</returns>
    private async Task<List<string>> NamesAsync(string query, Func<string, bool> ours)
    {
        var names = new List<string>();
        await using var command = new NpgsqlCommand(query, _session);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);
        while (await reader.ReadAsync(CancellationToken.None))
        {
            if (reader.GetString(0) is var name && ours(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>
    /// Runs a statement on the session.
    /// </summary>
    /// <param name="statement">The statement (its names passed the patterns: letters, digits and underscores).</param>
    /// <returns>A task.</returns>
    private async Task ExecuteAsync(string statement)
    {
        await using var command = new NpgsqlCommand(statement, _session);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}

using Npgsql;

namespace ODC.UnitTests.Support;

/// <summary>
/// Drops the tests' databases the way the cabinet drops an organization's (<c>OrganizationDatabaseAdmin</c>): never
/// <c>WITH (FORCE)</c>. A forced drop by an account that is no superuser (CI's has only <c>CREATEDB</c> and
/// <c>CREATEROLE</c>) must signal every backend of the database and fails with 42501 "permission denied to terminate
/// process" on one it may not signal — an autovacuum worker cleaning a database just migrated. The integration tests
/// have the same helper.
/// </summary>
internal static class TestDatabases
{
    /// <summary>
    /// How many times a drop is tried while another session still holds the database.
    /// </summary>
    private const int Attempts = 6;

    /// <summary>
    /// Ends the sessions the account may end there (those of roles whose privileges it has, never its own), then drops
    /// the database if it exists: a plain drop has the server stop its autovacuum workers itself and wait up to five
    /// seconds for the ended sessions to go. A session still there (one ending slowly) is waited for and tried again.
    /// </summary>
    /// <param name="connection">An open connection to another database of the server (<c>postgres</c>).</param>
    /// <param name="database">The database's name (made by the tests, never from input).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task DropAsync(NpgsqlConnection connection, string database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        for (var attempt = 1; ; attempt++)
        {
            await using (var end = new NpgsqlCommand(
                "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @database AND pid <> pg_backend_pid() AND usesysid IS NOT NULL AND pg_has_role(usesysid, 'USAGE')",
                connection))
            {
                end.Parameters.AddWithValue("database", database);
                await end.ExecuteNonQueryAsync(cancellationToken);
            }

            try
            {
                // Dropping a database removes its files: on a busy server that takes longer than the default 30 s.
                await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\"", connection) { CommandTimeout = 300 };
                await drop.ExecuteNonQueryAsync(cancellationToken);
                return;
            }
            catch (PostgresException inUse) when (inUse.SqlState == PostgresErrorCodes.ObjectInUse && attempt < Attempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
            }
        }
    }
}

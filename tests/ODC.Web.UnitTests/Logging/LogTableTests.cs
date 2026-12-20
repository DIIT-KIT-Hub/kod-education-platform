using Npgsql;
using ODC.Web.Logging;

namespace ODC.Web.UnitTests.Logging;

/// <summary>
/// The log table's step of the start on a real server (review R4-X03): it comes after the start's lock is given back, so it
/// must not touch the table's row in the catalog — which another server's start may be granting on — unless there is
/// something to take from the application role.
/// </summary>
public sealed class LogTableTests
{
    [Fact]
    public async Task The_log_table_is_touched_only_while_the_application_role_holds_something_of_it()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // A table of this session alone, and a role every server has.
        const string Role = "pg_monitor";
        const string Version = "SELECT xmin::text || ' ' || ctid::text FROM pg_class WHERE oid = to_regclass('logs_of_a_test')";
        const string Holds = "SELECT has_table_privilege('pg_monitor', 'logs_of_a_test', 'SELECT')::text";
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Pooling = false, Timeout = 60 }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync("CREATE TEMPORARY TABLE logs_of_a_test (x int)");
        var revoke = LoggingExtensions.RevokeHeld("logs_of_a_test", Role);

        // Nothing granted, then a grant to another role only: the row stays the very same version.
        var untouched = await ReadAsync(Version);
        await ExecuteAsync(revoke);
        Assert.Equal(untouched, await ReadAsync(Version));
        await ExecuteAsync("GRANT SELECT ON logs_of_a_test TO pg_read_all_stats");
        untouched = await ReadAsync(Version);
        await ExecuteAsync(revoke);
        Assert.Equal(untouched, await ReadAsync(Version));

        // What the role holds is taken.
        await ExecuteAsync("GRANT SELECT, INSERT ON logs_of_a_test TO pg_monitor; REVOKE ALL ON logs_of_a_test FROM pg_read_all_stats");
        Assert.Equal("true", await ReadAsync(Holds));
        await ExecuteAsync(revoke);
        Assert.Equal("false", await ReadAsync(Holds));

        async Task ExecuteAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        async Task<string> ReadAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            return (string)(await command.ExecuteScalarAsync(cancellationToken))!;
        }
    }
}

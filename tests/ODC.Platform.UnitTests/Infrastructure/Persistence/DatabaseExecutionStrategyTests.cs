using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.UnitTests.Infrastructure.Persistence;

/// <summary>
/// Which failures of the database are worth another try: one that passes by itself, never a wait that ran out of time.
/// </summary>
public sealed class DatabaseExecutionStrategyTests
{
    [Fact]
    public void A_wait_that_ran_out_of_time_is_not_tried_again()
    {
        Assert.True(DatabaseExecutionStrategy.TimedOut(new NpgsqlException("command", new TimeoutException())));
        Assert.True(DatabaseExecutionStrategy.TimedOut(new DbUpdateException("save", new NpgsqlException("pool", new TimeoutException()))));
        Assert.True(DatabaseExecutionStrategy.TimedOut(Refused(PostgresErrorCodes.LockNotAvailable)));
    }

    [Fact]
    public void A_deadlock_and_a_broken_connection_are()
    {
        Assert.False(DatabaseExecutionStrategy.TimedOut(null));
        Assert.False(DatabaseExecutionStrategy.TimedOut(new DbUpdateException("save", Refused(PostgresErrorCodes.DeadlockDetected))));
        Assert.False(DatabaseExecutionStrategy.TimedOut(new NpgsqlException("connection", new IOException())));
    }

    /// <summary>
    /// A refusal of PostgreSQL.
    /// </summary>
    /// <param name="state">The SQLSTATE.</param>
    /// <returns>The exception.</returns>
    private static PostgresException Refused(string state) => new("refused", "ERROR", "ERROR", state);
}

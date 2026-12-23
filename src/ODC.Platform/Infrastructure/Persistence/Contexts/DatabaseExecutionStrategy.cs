using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Runs a statement or a transaction again after a failure that passes by itself (a broken connection, a deadlock, a server
/// that restarts), at most <see cref="MaxRetries"/> times, but never one that ran out of time: a command past its timeout,
/// a pool without a free connection and a lock not given in time all say that the server is overloaded, and Npgsql counts
/// them as transient, so its own strategy would ask an overloaded server for the same work four times and keep the request
/// for minutes.
/// </summary>
/// <param name="dependencies">What the strategy needs of the context.</param>
internal sealed class DatabaseExecutionStrategy(ExecutionStrategyDependencies dependencies) : NpgsqlRetryingExecutionStrategy(dependencies, MaxRetries)
{
    /// <summary>
    /// How many times a failed statement or transaction runs again.
    /// </summary>
    public const int MaxRetries = 3;

    /// <summary>
    /// Whether a failure is a wait that ran out of time, at any depth.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> for a timeout of a command, of the pool or of a lock.</returns>
    internal static bool TimedOut(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException or PostgresException { SqlState: PostgresErrorCodes.LockNotAvailable })
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    protected override bool ShouldRetryOn(Exception? exception) => !TimedOut(exception) && base.ShouldRetryOn(exception);
}

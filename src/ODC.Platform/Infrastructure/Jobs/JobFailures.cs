using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Tells the failures that pass by themselves — a service that is down or busy — from the others, and how long to wait.
/// </summary>
internal static class JobFailures
{
    /// <summary>
    /// The first pause after a failure that costs no attempt.
    /// </summary>
    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The longest pause after one.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The pause after the first failure that costs an attempt; the next one is four times as long.
    /// </summary>
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether an exception passes by itself: the database is away, the storage or an organization the work depends on does not
    /// answer. A query that ran out of time does not (<see cref="TimedOut"/>).
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>Whether it passes.</returns>
    public static bool IsPassing(Exception exception)
    {
        if (TimedOut(exception))
        {
            return false;
        }

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OrganizationUnavailableException or StorageUnavailableException or NpgsqlException { IsTransient: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a query took longer than it may. Such an attempt counts (review R12-F04): the same query over the same data
    /// takes as long again, and repeated for a day it would only load the server. Only the database says so, by the
    /// <c>statement_timeout</c> of its application roles: a time that ran out on this side may as well be a pool without a free
    /// connection or a server that does not answer, which pass (review R16-04).
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>Whether it did.</returns>
    public static bool TimedOut(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.QueryCanceled })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a refusal says to come back later.
    /// </summary>
    /// <param name="error">The refusal.</param>
    /// <returns>Whether it passes.</returns>
    public static bool IsPassing(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Type is ErrorType.Unavailable or ErrorType.TooManyRequests;
    }

    /// <summary>
    /// The pause after a failure that costs no attempt.
    /// </summary>
    /// <param name="postponed">How many of them came in a row before.</param>
    /// <param name="asked">How long the service itself asked to wait.</param>
    /// <returns>The pause.</returns>
    public static TimeSpan WaitAfter(int postponed, TimeSpan? asked)
    {
        var wait = FirstWait * Math.Pow(2, Math.Clamp(postponed, 0, 10));
        wait = wait < LongestWait ? wait : LongestWait;
        return asked is { } longer && longer > wait ? longer : wait;
    }

    /// <summary>
    /// The pause after a failure that costs an attempt.
    /// </summary>
    /// <param name="attempts">How many attempts there were.</param>
    /// <returns>The pause.</returns>
    public static TimeSpan PauseAfter(int attempts) => FirstPause * Math.Pow(4, Math.Clamp(attempts - 1, 0, 4));
}

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ODC.Platform.Infrastructure.Telemetry;

/// <summary>
/// Counts the commands both contexts send, and their time, into the statistics of the request
/// (<see cref="RequestStatistics"/>): the request's log line then tells a slow request that waited for the database (an
/// N+1 read, a missing index) from one that waited for something else. Nothing is read or kept of the command itself.
/// </summary>
internal sealed class DatabaseCommandCounter : DbCommandInterceptor
{
    /// <inheritdoc />
    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Count(eventData);
        return base.ReaderExecuted(command, eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        Count(eventData);
        return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Count(eventData);
        return base.NonQueryExecuted(command, eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Count(eventData);
        return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        Count(eventData);
        return base.ScalarExecuted(command, eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        Count(eventData);
        return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        RequestStatistics.Current?.CountCommand(eventData.Duration);
        base.CommandFailed(command, eventData);
    }

    /// <inheritdoc />
    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        RequestStatistics.Current?.CountCommand(eventData.Duration);
        return base.CommandFailedAsync(command, eventData, cancellationToken);
    }

    /// <summary>
    /// Counts an executed command in the request's statistics.
    /// </summary>
    /// <param name="eventData">The event.</param>
    private static void Count(CommandExecutedEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        RequestStatistics.Current?.CountCommand(eventData.Duration);
    }
}

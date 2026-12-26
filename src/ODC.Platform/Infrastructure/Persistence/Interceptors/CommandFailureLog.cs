using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace ODC.Platform.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Logs a database command that failed, instead of Entity Framework Core, which writes an error for every one: a unique index
/// that decides a race is an answer the code expects (<see cref="Contexts.DatabaseErrors"/>), not a failure of the database.
/// Every other failure stays an error with the text of the command, never its values.
/// </summary>
/// <param name="logger">The logger.</param>
internal sealed partial class CommandFailureLog(ILogger<CommandFailureLog> logger) : DbCommandInterceptor
{
    /// <inheritdoc />
    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        Log(command, eventData);
        base.CommandFailed(command, eventData);
    }

    /// <inheritdoc />
    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Log(command, eventData);
        return base.CommandFailedAsync(command, eventData, cancellationToken);
    }

    /// <summary>
    /// Logs a failed command. The exception itself goes to the caller, and whoever does not expect it logs it.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exceptionType">The type of the exception.</param>
    /// <param name="sqlState">PostgreSQL's code of the error, when the server answered with one.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    /// <param name="commandText">The statement, with the names of its parameters.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A database command failed: {ExceptionType} {SqlState} after {Elapsed:0.0} ms: {CommandText}")]
    private static partial void LogFailed(ILogger logger, string exceptionType, string? sqlState, double elapsed, string commandText);

    /// <summary>
    /// Logs a statement a unique index refused.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="constraint">The index.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "A database command met a row that is there already: {Constraint}")]
    private static partial void LogDuplicate(ILogger logger, string? constraint);

    /// <summary>
    /// Logs the failure by what it is.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="eventData">The event.</param>
    private void Log(DbCommand command, CommandErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(eventData);
        var postgres = eventData.Exception as PostgresException;
        if (postgres?.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            LogDuplicate(logger, postgres.ConstraintName);
            return;
        }

        var exceptionType = eventData.Exception.GetType().Name;
        LogFailed(logger, exceptionType, postgres?.SqlState, eventData.Duration.TotalMilliseconds, command.CommandText);
    }
}

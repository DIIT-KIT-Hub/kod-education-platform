using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ODC.UnitTests.Support;

/// <summary>
/// Records the text of every command a context runs (an EF Core interceptor), so a test can show the SQL a query
/// produces and count what it reads instead of guessing.
/// </summary>
public sealed class SqlRecorder : DbCommandInterceptor
{
    /// <summary>
    /// The commands in the order they started.
    /// </summary>
    private readonly ConcurrentQueue<(string Text, IsolationLevel? Isolation)> _commands = new();

    /// <summary>
    /// Gets the recorded command texts.
    /// </summary>
    public IReadOnlyList<string> Commands => [.. _commands.Select(static c => c.Text)];

    /// <summary>
    /// Gets the recorded commands with the isolation level of the transaction each ran in (null: none).
    /// </summary>
    public IReadOnlyList<(string Text, IsolationLevel? Isolation)> Executions => [.. _commands];

    /// <summary>
    /// Forgets what was recorded.
    /// </summary>
    public void Clear() => _commands.Clear();

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        _commands.Enqueue((command.CommandText, command.Transaction?.IsolationLevel));
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        ArgumentNullException.ThrowIfNull(command);
        _commands.Enqueue((command.CommandText, command.Transaction?.IsolationLevel));
        return base.ReaderExecuting(command, eventData, result);
    }
}

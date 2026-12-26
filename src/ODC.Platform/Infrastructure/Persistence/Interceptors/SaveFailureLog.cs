using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Logs a save that failed, instead of Entity Framework Core, which writes an error for every one: a save that lost a race on
/// a unique index is a line of information naming the index, whether the code answers it itself or it becomes 409
/// <c>duplicate</c>; every other failure stays an error with its exception.
/// </summary>
/// <param name="logger">The logger.</param>
internal sealed partial class SaveFailureLog(ILogger<SaveFailureLog> logger) : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Log(eventData);
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Log(eventData);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    /// <summary>
    /// Logs a failed save.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="context">The context.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Saving the changes of {Context} failed")]
    private static partial void LogFailed(ILogger logger, string? context, Exception exception);

    /// <summary>
    /// Logs a save a unique index refused.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="context">The context.</param>
    /// <param name="constraint">The index.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A save of {Context} met a row that is there already: {Constraint}")]
    private static partial void LogDuplicate(ILogger logger, string? context, string? constraint);

    /// <summary>
    /// Logs the failure by what it is.
    /// </summary>
    /// <param name="eventData">The event.</param>
    private void Log(DbContextErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        // A row version another request changed first is no error of Entity Framework Core either (an event of its own).
        if (eventData.Exception is DbUpdateConcurrencyException)
        {
            return;
        }

        var context = eventData.Context?.GetType().Name;
        if (eventData.Exception is DbUpdateException update && DatabaseErrors.IsUniqueViolation(update))
        {
            LogDuplicate(logger, context, (update.InnerException as PostgresException)?.ConstraintName);
            return;
        }

        LogFailed(logger, context, eventData.Exception);
    }
}

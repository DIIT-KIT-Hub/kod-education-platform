using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Platform.Infrastructure.Persistence.Interceptors;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Who logs the failures of the database.
/// </summary>
internal static class FailureLogging
{
    /// <summary>
    /// Has the cabinet log failed commands and saves (<see cref="CommandFailureLog"/>, <see cref="SaveFailureLog"/>). The two
    /// events of Entity Framework Core say the same at Debug only: it cannot tell a race the code handles from a failure.
    /// </summary>
    /// <param name="options">The options of a context.</param>
    /// <param name="loggers">Creates the loggers.</param>
    /// <returns>The options.</returns>
    public static DbContextOptionsBuilder UseFailureLog(this DbContextOptionsBuilder options, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options
            .ConfigureWarnings(static warnings => warnings.Log(
                (CoreEventId.SaveChangesFailed, LogLevel.Debug),
                (RelationalEventId.CommandError, LogLevel.Debug)))
            .AddInterceptors(new CommandFailureLog(loggers.CreateLogger<CommandFailureLog>()), new SaveFailureLog(loggers.CreateLogger<SaveFailureLog>()));
    }

    /// <summary>
    /// Leaves out the warning that a property of a collection type is mapped as a scalar. It is meant for a list somebody
    /// forgot to map; the one such property of the model, the searched form of a document's text, is a <c>tsvector</c>: its
    /// CLR type can be enumerated, and the column is one value all the same. <c>ModelWarningTests</c> keeps it the only one.
    /// </summary>
    /// <param name="options">The options of the organizations' context.</param>
    /// <returns>The options.</returns>
    public static DbContextOptionsBuilder WithoutScalarCollectionWarning(this DbContextOptionsBuilder options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.ConfigureWarnings(static warnings => warnings.Ignore(CoreEventId.AccidentalScalarCollection));
    }
}

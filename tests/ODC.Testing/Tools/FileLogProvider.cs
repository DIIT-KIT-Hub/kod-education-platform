using System.Globalization;
using Microsoft.Extensions.Logging;

namespace ODC.Testing.Tools;

/// <summary>
/// Writes the warnings and errors of the code under test, with their exceptions, to the file the environment variable
/// <see cref="Variable"/> names. The pipeline only logs a reaction to an event that failed, so a test that waits for its
/// effect says nothing of the cause: run that test with the variable set and read the file.
/// </summary>
internal sealed class FileLogProvider : ILoggerProvider
{
    /// <summary>
    /// The environment variable that names the file.
    /// </summary>
    public const string Variable = "ODC_TEST_LOG";

    /// <summary>
    /// Serializes the writes of every logger of the process.
    /// </summary>
    private static readonly Lock Gate = new();

    /// <summary>
    /// The file the lines are added to.
    /// </summary>
    private readonly string _path;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileLogProvider"/> class.
    /// </summary>
    /// <param name="path">The file the lines are added to.</param>
    private FileLogProvider(string path) => _path = path;

    /// <summary>
    /// Adds the provider when the environment asks for the log.
    /// </summary>
    /// <param name="logging">The logging of a service collection.</param>
    public static void AddTo(ILoggingBuilder logging)
    {
        ArgumentNullException.ThrowIfNull(logging);
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } path)
        {
#pragma warning disable CA2000 // The provider belongs to the logging of the service collection, which disposes of it.
            logging.AddProvider(new FileLogProvider(path));
#pragma warning restore CA2000
        }
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new FileLogger(_path, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
        // Every line is written and closed at once: nothing is held.
    }

    /// <summary>
    /// A logger of one category.
    /// </summary>
    /// <param name="path">The file the lines are added to.</param>
    /// <param name="category">The category.</param>
    private sealed class FileLogger(string path, string category) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var line = string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.UtcNow:O} {logLevel} {category}: {formatter(state, exception)}{Environment.NewLine}{exception}{Environment.NewLine}");
            lock (Gate)
            {
                File.AppendAllText(path, line);
            }
        }
    }
}

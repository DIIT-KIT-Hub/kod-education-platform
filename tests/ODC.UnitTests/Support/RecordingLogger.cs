using Microsoft.Extensions.Logging;

namespace ODC.UnitTests.Support;

/// <summary>
/// A logger that keeps the formatted messages (for tests that wait for or check what a service logged).
/// </summary>
/// <typeparam name="T">The category.</typeparam>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    /// <summary>
    /// The messages written so far.
    /// </summary>
    private readonly List<string> _messages = [];

    /// <summary>
    /// Gets a copy of the messages written so far.
    /// </summary>
    public IReadOnlyList<string> Messages
    {
        get
        {
            lock (_messages)
            {
                return [.. _messages];
            }
        }
    }

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        lock (_messages)
        {
            _messages.Add(formatter(state, exception));
        }
    }
}

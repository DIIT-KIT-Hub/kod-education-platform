using System.Security.Cryptography;
using System.Threading.Channels;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// What this process has to tell the broker (singleton): a request leaves a message here and goes on, and
/// <see cref="BrokerService"/> publishes it. Nothing waits for the broker: while it is not connected, or too much waits
/// already, a message is dropped with a throttled line, a metric and a degraded readiness — never a failed request and
/// never a failed delivery attempt, since the dispatcher finds the messages of the outbox after their grace and every
/// signal is only a hint.
/// </summary>
/// <param name="time">The clock.</param>
/// <param name="throttle">Limits the lines about dropped messages.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The cabinet's metrics (none in a container without them).</param>
internal sealed partial class BrokerOutgoing(TimeProvider time, LogThrottle throttle, ILogger<BrokerOutgoing> logger, OdcMetrics? metrics = null)
{
    /// <summary>
    /// The most messages of each kind that wait to be published.
    /// </summary>
    public const int Capacity = 2048;

    /// <summary>
    /// The kind of the pointers in the metrics.
    /// </summary>
    public const string PointerKind = "pointer";

    /// <summary>
    /// The kind of the signals in the metrics.
    /// </summary>
    public const string SignalKind = "signal";

    /// <summary>
    /// How long a pointer that was not published keeps the readiness degraded.
    /// </summary>
    internal static readonly TimeSpan FailureMemory = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The pointers waiting.
    /// </summary>
    private readonly Channel<OutgoingMessage> _pointers = Channel.CreateBounded<OutgoingMessage>(Capacity);

    /// <summary>
    /// The signals waiting.
    /// </summary>
    private readonly Channel<OutgoingMessage> _signals = Channel.CreateBounded<OutgoingMessage>(Capacity);

    /// <summary>
    /// Whether the connection's service runs in this process: an operator's command never starts it, so what a command
    /// would say is left out without a word.
    /// </summary>
    private volatile bool _started;

    /// <summary>
    /// Whether the broker is connected.
    /// </summary>
    private volatile bool _connected;

    /// <summary>
    /// When a pointer was last not published (UTC ticks, 0 for never).
    /// </summary>
    private long _failedAt;

    /// <summary>
    /// Gets the random name of this process, sent with every message: a process leaves out the signals it sent itself.
    /// </summary>
    public string Instance { get; } = RandomNumberGenerator.GetHexString(32, lowercase: true);

    /// <summary>
    /// Gets the pointers to publish.
    /// </summary>
    public ChannelReader<OutgoingMessage> Pointers => _pointers.Reader;

    /// <summary>
    /// Gets the signals to publish.
    /// </summary>
    public ChannelReader<OutgoingMessage> Signals => _signals.Reader;

    /// <summary>
    /// Gets a value indicating whether the broker is connected.
    /// </summary>
    public bool IsConnected => _connected;

    /// <summary>
    /// Gets a value indicating whether a pointer could not be published within the last <see cref="FailureMemory"/>.
    /// </summary>
    public bool FailedRecently => Interlocked.Read(ref _failedAt) is > 0 and var at && time.GetUtcNow().UtcTicks - at < FailureMemory.Ticks;

    /// <summary>
    /// Leaves a pointer to be published.
    /// </summary>
    /// <param name="pointer">The pointer.</param>
    /// <returns><see langword="false"/> when it was dropped.</returns>
    public bool Send(OutboxPointer pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (!_started)
        {
            return false;
        }

        if (_connected && _pointers.Writer.TryWrite(new OutgoingMessage(pointer.ToBody(), pointer.Batch.ToString("D"), OdcTelemetry.CurrentTraceParent())))
        {
            return true;
        }

        PointerLost("dropped", null);
        return false;
    }

    /// <summary>
    /// Leaves a signal to be published.
    /// </summary>
    /// <param name="signal">The signal.</param>
    /// <returns><see langword="false"/> when it was dropped.</returns>
    public bool Send(SignalMessage signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        if (!_started)
        {
            return false;
        }

        if (_connected && _signals.Writer.TryWrite(new OutgoingMessage(signal.ToBody(), null, null)))
        {
            return true;
        }

        metrics?.RecordBrokerPublished(SignalKind, "dropped");
        if (throttle.Count("broker-signal-dropped") is { } count)
        {
            LogSignalDropped(logger, signal.Name, count);
        }

        return false;
    }

    /// <summary>
    /// The connection's service runs in this process.
    /// </summary>
    public void Started() => _started = true;

    /// <summary>
    /// The broker is connected and its objects were found.
    /// </summary>
    public void Connected() => _connected = true;

    /// <summary>
    /// The connection ended: what still waits is dropped, since the database already holds it.
    /// </summary>
    public void Disconnected()
    {
        _connected = false;
        while (_pointers.Reader.TryRead(out _))
        {
            PointerLost("dropped", null);
        }

        while (_signals.Reader.TryRead(out _))
        {
            metrics?.RecordBrokerPublished(SignalKind, "dropped");
        }
    }

    /// <summary>
    /// Records a message that did not reach a queue of the broker.
    /// </summary>
    /// <param name="outcome"><c>dropped</c> or <c>failed</c>.</param>
    /// <param name="exception">The failure, if there was one.</param>
    public void PointerLost(string outcome, Exception? exception)
    {
        Interlocked.Exchange(ref _failedAt, time.GetUtcNow().UtcTicks);
        metrics?.RecordBrokerPublished(PointerKind, outcome);
        if (throttle.Count("broker-pointer-lost") is { } count)
        {
            LogPointerLost(logger, count, exception);
        }
    }

    /// <summary>
    /// Logs pointers that did not reach the broker.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last line.</param>
    /// <param name="exception">The last failure, if there was one.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} pointer(s) to the outbox did not reach the broker; the worker's sweep delivers the messages after their grace")]
    private static partial void LogPointerLost(ILogger logger, int count, Exception? exception);

    /// <summary>
    /// Logs signals that were not sent.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="signal">The last signal.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} signal(s) to the other processes were not sent, the last one {Signal}; their own rounds find the work")]
    private static partial void LogSignalDropped(ILogger logger, string signal, int count);
}

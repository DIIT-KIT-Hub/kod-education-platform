using System.Collections.Immutable;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// The signals of this process (singleton): what it publishes goes to <see cref="BrokerOutgoing"/>, what the others
/// sent comes from <see cref="BrokerService"/> to its subscribers.
/// </summary>
/// <param name="outgoing">The messages to publish.</param>
/// <param name="throttle">Limits the lines about signals that cannot be read.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The cabinet's metrics (none in a container without them).</param>
internal sealed partial class Signals(BrokerOutgoing outgoing, LogThrottle throttle, ILogger<Signals> logger, OdcMetrics? metrics = null) : ISignals
{
    /// <summary>
    /// Guards the changes of <see cref="_subscriptions"/>.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The subscriptions, replaced as a whole.
    /// </summary>
    private ImmutableArray<Subscription> _subscriptions = [];

    /// <inheritdoc />
    public void Publish(string name, params Guid[] ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        Check(name);
        if (ids.Length <= SignalMessage.MaxIds)
        {
            _ = outgoing.Send(new SignalMessage(name, ids));
            return;
        }

        foreach (var part in ids.Chunk(SignalMessage.MaxIds))
        {
            _ = outgoing.Send(new SignalMessage(name, part));
        }
    }

    /// <inheritdoc />
    public IDisposable Subscribe(string name, Action<IReadOnlyList<Guid>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Check(name);
        var subscription = new Subscription(this, name, handler);
        lock (_gate)
        {
            _subscriptions = _subscriptions.Add(subscription);
        }

        return subscription;
    }

    /// <summary>
    /// Gives a signal that came from the broker to its subscribers.
    /// </summary>
    /// <param name="body">The body of the message.</param>
    /// <param name="sender">The random name of the process that sent it.</param>
    /// <returns><see langword="true"/> when it was a signal of another process.</returns>
    public bool Receive(ReadOnlyMemory<byte> body, string? sender)
    {
        if (string.Equals(sender, outgoing.Instance, StringComparison.Ordinal))
        {
            // The exchange sends every signal to every process, this one included: it already did what the signal asks.
            return false;
        }

        if (SignalMessage.Read(body) is not { } signal)
        {
            if (throttle.Count("broker-signal-unreadable") is { } count)
            {
                LogUnreadable(logger, count);
            }

            return false;
        }

        metrics?.RecordSignalReceived(signal.Name);
        ImmutableArray<Subscription> subscriptions;
        lock (_gate)
        {
            subscriptions = _subscriptions;
        }

        foreach (var subscription in subscriptions)
        {
            if (!string.Equals(subscription.Name, signal.Name, StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                subscription.Handler(signal.Ids);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // A hint that could not be taken: the work's own round finds what it was about.
                LogHandlerFailed(logger, signal.Name, exception);
            }
        }

        return true;
    }

    /// <summary>
    /// Refuses a name that is no signal of the cabinet (a mistake of the code).
    /// </summary>
    /// <param name="name">The name.</param>
    private static void Check(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!SignalNames.All.Contains(name))
        {
            throw new ArgumentException($"Unknown signal {name}.", nameof(name));
        }
    }

    /// <summary>
    /// Logs signals that could not be read.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} signal(s) of the broker could not be read and were ignored")]
    private static partial void LogUnreadable(ILogger logger, int count);

    /// <summary>
    /// Logs a subscriber that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="signal">The signal.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The signal {Signal} could not be taken")]
    private static partial void LogHandlerFailed(ILogger logger, string signal, Exception exception);

    /// <summary>
    /// Ends a subscription.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    private void Remove(Subscription subscription)
    {
        lock (_gate)
        {
            _subscriptions = _subscriptions.Remove(subscription);
        }
    }

    /// <summary>
    /// A subscription.
    /// </summary>
    /// <param name="owner">The signals it belongs to.</param>
    /// <param name="name">The signal.</param>
    /// <param name="handler">The handler.</param>
    private sealed class Subscription(Signals owner, string name, Action<IReadOnlyList<Guid>> handler) : IDisposable
    {
        /// <summary>
        /// Gets the signal.
        /// </summary>
        public string Name => name;

        /// <summary>
        /// Gets the handler.
        /// </summary>
        public Action<IReadOnlyList<Guid>> Handler => handler;

        /// <inheritdoc />
        public void Dispose() => owner.Remove(this);
    }
}

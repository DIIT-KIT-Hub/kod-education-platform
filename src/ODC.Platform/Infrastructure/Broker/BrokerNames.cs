namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// The names of the broker's objects. The durable ones are declared by the operator's definitions file and never by the
/// cabinet; a process declares only its own queue of signals.
/// </summary>
internal static class BrokerNames
{
    /// <summary>
    /// The direct exchange that takes the pointers to the outbox.
    /// </summary>
    public const string OutboxExchange = "odc.outbox";

    /// <summary>
    /// The routing key of a pointer.
    /// </summary>
    public const string DeliverKey = "deliver";

    /// <summary>
    /// The quorum queue the workers read the pointers from.
    /// </summary>
    public const string DeliverQueue = "odc.outbox.deliver";

    /// <summary>
    /// The fanout exchange of the signals.
    /// </summary>
    public const string SignalsExchange = "odc.signals";

    /// <summary>
    /// The beginning of the name of every process's own queue of signals.
    /// </summary>
    public const string SignalsQueuePrefix = "odc.signals.";

    /// <summary>
    /// The type of a message that is a pointer.
    /// </summary>
    public const string PointerType = "odc.outbox.saved";

    /// <summary>
    /// The type of a message that is a signal.
    /// </summary>
    public const string SignalType = "odc.signal";

    /// <summary>
    /// The content type of every message.
    /// </summary>
    public const string ContentType = "application/json";

    /// <summary>
    /// The header with the W3C trace context.
    /// </summary>
    public const string TraceParentHeader = "traceparent";
}

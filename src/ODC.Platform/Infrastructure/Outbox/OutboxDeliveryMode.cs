namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// Who delivers the outbox messages a request wrote.
/// </summary>
public enum OutboxDeliveryMode
{
    /// <summary>
    /// The request itself, right after it succeeded (<see cref="OutboxDelivery"/>).
    /// </summary>
    Inline,

    /// <summary>
    /// A worker: the request only sends it a pointer to the messages through the broker (<see cref="BrokerOutbox"/>).
    /// </summary>
    Broker,
}

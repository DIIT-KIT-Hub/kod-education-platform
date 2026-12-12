namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// A handler had an outbox message: a later delivery of the message (a retry after another handler failed, a dispatcher
/// round after a crash, the operator's <c>outbox retry</c> of a dead one) skips it. It keeps a retry from running a
/// handler that already succeeded, not two deliveries that run at once from both running it: a handler bears a second
/// delivery itself (<see cref="DeliveredMessage.Id"/>, a notification's origin; review R4-T06). Kept in the database of
/// the message as long as the message (review R4-W04).
/// </summary>
/// <param name="messageId">The outbox message.</param>
/// <param name="handler">The handler's full type name.</param>
/// <param name="processedAt">When it had the message.</param>
public sealed class InboxMessage(Guid messageId, string handler, DateTimeOffset processedAt)
{
    /// <summary>
    /// The longest handler name kept.
    /// </summary>
    public const int MaxHandlerLength = 300;

    /// <summary>
    /// Gets the outbox message.
    /// </summary>
    public Guid MessageId { get; private set; } = messageId;

    /// <summary>
    /// Gets the handler's full type name.
    /// </summary>
    public string Handler { get; private set; } = handler;

    /// <summary>
    /// Gets when it had the message.
    /// </summary>
    public DateTimeOffset ProcessedAt { get; private set; } = processedAt;
}

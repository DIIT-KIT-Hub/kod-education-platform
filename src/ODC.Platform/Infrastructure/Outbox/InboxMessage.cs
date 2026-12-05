namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// A handler had an outbox message: a second delivery of the message (a retry after another handler failed, a
/// dispatcher round after a crash) skips it. Kept in the database of the message.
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

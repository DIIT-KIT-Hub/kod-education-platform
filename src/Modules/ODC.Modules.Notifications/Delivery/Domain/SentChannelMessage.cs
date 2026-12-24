using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// That a notification is being sent, or was sent, through a channel other than e-mail (master database). It is written before
/// the message leaves, since a push service or a messenger cannot be part of a save: a delivery done again after a crash finds
/// it and tells nobody twice. The recent rows of a person hold the limits per item and per hour. Kept for two days.
/// </summary>
[AuditIgnore]
public sealed class SentChannelMessage : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SentChannelMessage"/> class.
    /// </summary>
    /// <param name="id">The key of the delivery.</param>
    /// <param name="userId">The recipient (a <see cref="User"/>).</param>
    /// <param name="channel">The channel.</param>
    /// <param name="entityId">What the notification concerns (the document, the request).</param>
    /// <param name="sentAt">When.</param>
    public SentChannelMessage(Guid id, Guid userId, NotificationChannel channel, Guid entityId, DateTimeOffset sentAt)
    {
        Id = id;
        UserId = userId;
        Channel = channel;
        EntityId = entityId;
        SentAt = sentAt;
    }

    /// <summary>
    /// Gets the recipient.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the channel.
    /// </summary>
    public NotificationChannel Channel { get; private set; }

    /// <summary>
    /// Gets what the notification concerns.
    /// </summary>
    public Guid EntityId { get; private set; }

    /// <summary>
    /// Gets when the message was handed over.
    /// </summary>
    public DateTimeOffset SentAt { get; private set; }
}

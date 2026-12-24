using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// That an immediate e-mail about a notification was queued (master database, in the very save that queues it). Its identifier
/// is derived from the notification, so a delivery done again after a crash finds it and queues nothing; the recent rows of a
/// person hold the limits per item and per hour. Kept for two days.
/// </summary>
[AuditIgnore]
public sealed class SentNotificationEmail : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SentNotificationEmail"/> class.
    /// </summary>
    /// <param name="id">The key of the delivery.</param>
    /// <param name="userId">The recipient (a <see cref="User"/>).</param>
    /// <param name="entityId">What the notification concerns (the document, the request).</param>
    /// <param name="queuedAt">When.</param>
    public SentNotificationEmail(Guid id, Guid userId, Guid entityId, DateTimeOffset queuedAt)
    {
        Id = id;
        UserId = userId;
        EntityId = entityId;
        QueuedAt = queuedAt;
    }

    /// <summary>
    /// Gets the recipient.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets what the notification concerns.
    /// </summary>
    public Guid EntityId { get; private set; }

    /// <summary>
    /// Gets when the e-mail was queued.
    /// </summary>
    public DateTimeOffset QueuedAt { get; private set; }
}

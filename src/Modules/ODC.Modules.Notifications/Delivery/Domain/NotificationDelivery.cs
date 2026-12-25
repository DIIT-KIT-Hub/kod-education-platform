using ODC.Modules.Notifications.Notifications.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// An immediate delivery of a notification through a channel (the organization's database, written by the very save that writes
/// the notification, so nothing is lost with the process). A notification that only repeats (new messages of a chat) gets none.
/// </summary>
[AuditIgnore]
public sealed class NotificationDelivery : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationDelivery"/> class that waits.
    /// </summary>
    /// <param name="notificationId">The <see cref="Notification"/>.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="createdAt">When the notification was saved, or later when its delivery is put off.</param>
    public NotificationDelivery(Guid notificationId, NotificationChannel channel, DateTimeOffset createdAt)
    {
        NotificationId = notificationId;
        Channel = channel;
        CreatedAt = createdAt;
        State = DeliveryState.Waiting;
    }

    /// <summary>
    /// Gets the notification.
    /// </summary>
    public Guid NotificationId { get; private set; }

    /// <summary>
    /// Gets the channel.
    /// </summary>
    public NotificationChannel Channel { get; private set; }

    /// <summary>
    /// Gets what became of it.
    /// </summary>
    public DeliveryState State { get; private set; }

    /// <summary>
    /// Gets when the notification was saved, or later when its delivery is put off: the delay counts from here.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets until when a server works on it; another one takes it over afterwards.
    /// </summary>
    public DateTimeOffset? ClaimedUntil { get; private set; }

    /// <summary>
    /// Records what became of it.
    /// </summary>
    /// <param name="state">Sent or deferred.</param>
    public void Settle(DeliveryState state)
    {
        State = state;
        ClaimedUntil = null;
    }
}

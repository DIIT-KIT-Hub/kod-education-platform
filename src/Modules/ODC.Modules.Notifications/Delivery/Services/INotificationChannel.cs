using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Notifications.Domain;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// A way to tell a person of a notification outside the cabinet right after the event. A further channel (a messenger, a push)
/// is another implementation, its value of <see cref="NotificationChannel"/> and its modes in <see cref="DeliveryPreferences"/>;
/// the reactions that make the notifications know nothing of it. Created with every notification saved, so it stays light: what
/// a delivery needs is taken in <see cref="DeliverAsync"/>.
/// </summary>
internal interface INotificationChannel
{
    /// <summary>
    /// Gets the channel.
    /// </summary>
    NotificationChannel Channel { get; }

    /// <summary>
    /// Gets a value indicating whether the server can use the channel (it is configured).
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Whether the channel tells of a kind at once at all.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>False for a kind something else tells of already.</returns>
    bool Carries(NotificationKind kind);

    /// <summary>
    /// Hands a notification over. Called when the person's preference is <see cref="DeliveryMode.Immediately"/>, the
    /// notification is still unread and the person may still be told; called again for the same one after a crash, when it must
    /// tell nobody twice.
    /// </summary>
    /// <param name="notification">The saved notification.</param>
    /// <param name="recipient">The recipient, with their preferences.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    Task<DeliveryOutcome> DeliverAsync(DeliverableNotification notification, DeliveryRecipient recipient, CancellationToken cancellationToken);
}

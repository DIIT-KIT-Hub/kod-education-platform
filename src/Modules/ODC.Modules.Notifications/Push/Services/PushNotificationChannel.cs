using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Push.Options;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// The channel of the browsers (Web Push).
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="services">The scope's services: what sends the messages is created only by a delivery.</param>
internal sealed class PushNotificationChannel(IOptions<PushOptions> options, IServiceProvider services) : INotificationChannel
{
    /// <inheritdoc />
    public NotificationChannel Channel => NotificationChannel.Push;

    /// <inheritdoc />
    public bool IsEnabled => options.Value.IsEnabled;

    /// <inheritdoc />
    public bool Carries(NotificationKind kind) => true;

    /// <inheritdoc />
    public Task<DeliveryOutcome> DeliverAsync(DeliverableNotification notification, DeliveryRecipient recipient, CancellationToken cancellationToken)
        => services.GetRequiredService<PushMessages>().DeliverAsync(notification, recipient, cancellationToken);
}

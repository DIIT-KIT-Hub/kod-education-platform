using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Telegram.Options;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// The channel of Telegram.
/// </summary>
/// <param name="options">The bot.</param>
/// <param name="services">The scope's services: what sends the messages is created only by a delivery.</param>
internal sealed class TelegramNotificationChannel(IOptions<TelegramOptions> options, IServiceProvider services) : INotificationChannel
{
    /// <inheritdoc />
    public NotificationChannel Channel => NotificationChannel.Telegram;

    /// <inheritdoc />
    public bool IsEnabled => options.Value.IsEnabled;

    /// <inheritdoc />
    public bool Carries(NotificationKind kind) => true;

    /// <inheritdoc />
    public Task<DeliveryOutcome> DeliverAsync(DeliverableNotification notification, DeliveryRecipient recipient, CancellationToken cancellationToken)
        => services.GetRequiredService<TelegramMessages>().DeliverAsync(notification, recipient, cancellationToken);
}

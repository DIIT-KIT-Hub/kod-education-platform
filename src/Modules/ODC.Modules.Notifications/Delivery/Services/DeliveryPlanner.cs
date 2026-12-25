using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Notifications.Domain;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Decides, as notifications are saved, which of them also go outside the cabinet at once. The rows it makes are saved with the
/// notifications; the delivery itself is a background work (<see cref="NotificationDeliveryService"/>), so the request that
/// caused them waits for nothing.
/// </summary>
/// <param name="channels">The channels.</param>
/// <param name="preferences">The preferences of the people.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DeliveryPlanner(IEnumerable<INotificationChannel> channels, DeliveryPreferenceStore preferences, ILogger<DeliveryPlanner> logger)
{
    /// <summary>
    /// Makes the deliveries of new notifications.
    /// </summary>
    /// <param name="notifications">The new notifications (not the ones that only repeat).</param>
    /// <param name="later">How much later than usual they go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deliveries to save.</returns>
    public async Task<List<NotificationDelivery>> PlanAsync(IReadOnlyCollection<Notification> notifications, TimeSpan later, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        var candidates = (from channel in channels
                          where channel.IsEnabled
                          from notification in notifications
                          where channel.Carries(notification.Kind)
                          select (channel.Channel, Notification: notification)).ToList();
        if (candidates.Count == 0)
        {
            return [];
        }

        try
        {
            var chosen = await preferences.ReadAsync([.. candidates.Select(static c => c.Notification.UserId)], cancellationToken);
            candidates.RemoveAll(c => chosen(c.Notification.UserId).ModeOf(c.Channel, NotificationCategories.Of(c.Notification.Kind)) != DeliveryMode.Immediately);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A notification never fails because of an e-mail: every one is planned then, and the delivery asks the
            // preferences again before it sends anything.
            LogUnread(logger, exception);
        }

        return [.. candidates.Select(c => new NotificationDelivery(c.Notification.Id, c.Channel, c.Notification.CreatedAt + later))];
    }

    /// <summary>
    /// Logs preferences that could not be read.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The delivery preferences could not be read; the delivery reads them again")]
    private static partial void LogUnread(ILogger logger, Exception exception);
}

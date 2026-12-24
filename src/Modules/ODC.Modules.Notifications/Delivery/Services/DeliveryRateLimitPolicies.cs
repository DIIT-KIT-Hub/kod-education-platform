using ODC.Modules.Notifications.Delivery.Options;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// The names of the rate limit policies of the settings of the notifications.
/// </summary>
internal static class DeliveryRateLimitPolicies
{
    /// <summary>
    /// The settings one person saves: <see cref="NotificationRateLimitOptions.NotificationSettings"/> a minute.
    /// </summary>
    public const string Settings = "notification-settings";

    /// <summary>
    /// The unsubscribe links one address uses: <see cref="NotificationRateLimitOptions.NotificationUnsubscribe"/> a minute.
    /// </summary>
    public const string Unsubscribe = "notification-unsubscribe";

    /// <summary>
    /// The browsers one person turns on or off: <see cref="NotificationRateLimitOptions.NotificationPushChanges"/> an hour.
    /// </summary>
    public const string PushChanges = "notification-push-changes";

    /// <summary>
    /// The test notifications one person sends: <see cref="NotificationRateLimitOptions.NotificationPushTests"/> in ten minutes.
    /// </summary>
    public const string PushTests = "notification-push-tests";

    /// <summary>
    /// The links and the disconnections of Telegram: <see cref="NotificationRateLimitOptions.NotificationTelegramLinks"/> an hour.
    /// </summary>
    public const string TelegramLinks = "notification-telegram-links";
}

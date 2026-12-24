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
}

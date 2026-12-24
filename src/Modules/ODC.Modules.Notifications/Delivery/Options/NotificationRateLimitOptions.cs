using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Notifications.Delivery.Options;

/// <summary>
/// The rate limits of the settings of the notifications, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class NotificationRateLimitOptions
{
    /// <summary>
    /// Gets or sets how often one person saves the settings of their notifications in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int NotificationSettings { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many unsubscribe links one address opens or posts in a minute (nobody is signed in there; a mail
    /// provider posts for many people from a few addresses).
    /// </summary>
    [Range(1, 10_000)]
    public int NotificationUnsubscribe { get; set; } = 120;
}

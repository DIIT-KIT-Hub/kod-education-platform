namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// A way to tell a person of a notification outside the cabinet.
/// </summary>
public enum NotificationChannel
{
    /// <summary>E-mail to the address of the account.</summary>
    Email = 0,

    /// <summary>A notification of the browsers the person turned them on in (Web Push).</summary>
    Push = 1,

    /// <summary>A message of the cabinet's bot to the chat the person linked.</summary>
    Telegram = 2,
}

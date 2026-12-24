using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Notifications.Services;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// The addresses of notifications in the client.
/// </summary>
internal static class NotificationLinks
{
    /// <summary>
    /// The page that opens a notification by its identifier alone: an address that names neither the item nor the organization,
    /// for the messages somebody else can read.
    /// </summary>
    internal const string OpenPath = "/notifications/open/";

    /// <summary>
    /// The path of the item: in its organization, or the plain one of the cabinet's own news and requests.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <returns>The path, from the root of the site.</returns>
    public static string PathOf(DeliverableNotification notification)
        => NotificationRecipients.IsAboutThePlatform(notification.Kind)
            ? notification.Link
            : $"/o/{Uri.EscapeDataString(notification.Organization.Code)}{notification.Link}";
}

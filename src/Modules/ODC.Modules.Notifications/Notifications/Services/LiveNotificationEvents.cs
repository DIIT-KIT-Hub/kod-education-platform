using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Platform.Shared.Realtime;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// Pushes notifications and unread counts to every open page of their user through the platform's live messages. The
/// method names are what the client listens to (<c>NotificationSync</c>).
/// </summary>
/// <param name="live">The live messages.</param>
internal sealed class LiveNotificationEvents(ILiveMessages live) : INotificationEvents
{
    /// <inheritdoc />
    public void Received(Guid userId, NotificationDto notification, int unreadCount)
        => live.Send([userId], "NotificationReceived", notification, unreadCount);

    /// <inheritdoc />
    public void Changed(Guid userId, int unreadCount) => live.Send([userId], "NotificationsChanged", unreadCount);
}

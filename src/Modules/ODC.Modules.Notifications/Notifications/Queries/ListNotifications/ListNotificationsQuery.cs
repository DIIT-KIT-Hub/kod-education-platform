using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Notifications.Queries.ListNotifications;

/// <summary>
/// Paging and filter of the notification list.
/// </summary>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record ListNotificationsQuery : PageRequest, IQuery<PagedResult<NotificationDto>>
{
    /// <summary>
    /// Gets a value indicating whether only unread notifications are listed.
    /// </summary>
    public bool? UnreadOnly { get; init; }
}

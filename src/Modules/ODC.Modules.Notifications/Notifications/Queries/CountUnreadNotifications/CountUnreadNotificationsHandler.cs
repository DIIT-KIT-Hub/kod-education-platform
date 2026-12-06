using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;

/// <summary>
/// Counts.
/// </summary>
/// <param name="inbox">The user's notifications.</param>
internal sealed class CountUnreadNotificationsHandler(NotificationInbox inbox) : IRequestHandler<CountUnreadNotificationsQuery, int>
{
    /// <inheritdoc />
    public Task<int> HandleAsync(CountUnreadNotificationsQuery request, CancellationToken cancellationToken) => inbox.CountUnreadAsync(cancellationToken);
}

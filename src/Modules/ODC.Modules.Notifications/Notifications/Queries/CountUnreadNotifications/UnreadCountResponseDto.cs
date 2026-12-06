namespace ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;

/// <summary>
/// Answer of <c>GET /api/v1/notifications/unread-count</c>.
/// </summary>
/// <param name="Count">The number of unread notifications.</param>
public sealed record UnreadCountResponseDto(int Count);

using ODC.Modules.Notifications.Delivery.Domain;

namespace ODC.Modules.Notifications.Delivery.Commands.Unsubscribe;

/// <summary>
/// Answer of <c>POST /api/v1/notifications/unsubscribe</c>: what the link stops, and nothing of the account.
/// </summary>
/// <param name="Category">The category, or <see langword="null"/> for every e-mail about notifications.</param>
public sealed record UnsubscribedDto(NotificationCategory? Category);

using ODC.Modules.Notifications.Delivery.Domain;

namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// What an unsubscribe link stops.
/// </summary>
/// <param name="UserId">The account the e-mail was sent to.</param>
/// <param name="Category">The category, or <see langword="null"/> for every e-mail about notifications.</param>
internal sealed record UnsubscribeTarget(Guid UserId, NotificationCategory? Category);

using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Notifications.Domain;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// An unread notification as the digest reads it.
/// </summary>
/// <param name="Id">The notification.</param>
/// <param name="UserId">The recipient.</param>
/// <param name="Kind">What it tells about.</param>
/// <param name="EntityId">What it concerns.</param>
/// <param name="Subject">The item.</param>
/// <param name="Link">The address of the item in the client.</param>
/// <param name="Count">How many events it stands for.</param>
/// <param name="CreatedAt">When the last of them happened.</param>
/// <param name="Delivery">What became of its immediate e-mail, or <see langword="null"/> without one.</param>
/// <param name="Code">The value its title is built with.</param>
internal sealed record DigestRow(
    Guid Id,
    Guid UserId,
    NotificationKind Kind,
    Guid EntityId,
    string Subject,
    string Link,
    int Count,
    DateTimeOffset CreatedAt,
    DeliveryState? Delivery,
    string? Code);

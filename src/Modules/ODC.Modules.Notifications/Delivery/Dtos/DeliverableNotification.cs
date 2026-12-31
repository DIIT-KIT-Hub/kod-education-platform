using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// A saved notification as the channels see it. It carries no quotation (<see cref="Notification.Preview"/>): the text of a
/// message, a comment or an answer never leaves the cabinet.
/// </summary>
/// <param name="Id">The notification.</param>
/// <param name="Kind">What it tells about.</param>
/// <param name="EntityId">What it concerns.</param>
/// <param name="Subject">The number or title of the item, as the cabinet shows it.</param>
/// <param name="Link">The address of the item in the client.</param>
/// <param name="Count">How many events it stands for.</param>
/// <param name="CreatedAt">When the last of them happened.</param>
/// <param name="Organization">The organization it was saved in.</param>
/// <param name="Code">The value its title is built with (<see cref="Notification.Code"/>).</param>
internal sealed record DeliverableNotification(
    Guid Id,
    NotificationKind Kind,
    Guid EntityId,
    string Subject,
    string Link,
    int Count,
    DateTimeOffset CreatedAt,
    Organization Organization,
    string? Code = null);

using System.Linq.Expressions;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Models;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// The database projection of notifications.
/// </summary>
internal static class NotificationRows
{
    /// <summary>
    /// Gets the projection of a notification for display (translatable to SQL).
    /// </summary>
    public static Expression<Func<Notification, NotificationDto>> Dto { get; } = static n => new NotificationDto(
        n.Id,
        n.Kind,
        n.ActorId == null
            ? null
            : new UserRefDto(n.Actor!.Id, n.Actor.LastName + " " + n.Actor.FirstName + (n.Actor.MiddleName != null ? " " + n.Actor.MiddleName : string.Empty), n.Actor.PhotoId),
        n.EntityId,
        n.Subject,
        n.Preview,
        n.Code,
        n.Link,
        n.Count,
        n.CreatedAt,
        n.ReadAt,
        Guid.Empty,
        string.Empty);

    /// <summary>
    /// Names the organization a notification comes from.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="organization">Its organization.</param>
    /// <returns>The notification with its organization.</returns>
    public static NotificationDto In(NotificationDto notification, Organization organization)
        => notification with { OrganizationId = organization.Id, OrganizationCode = organization.Code };
}

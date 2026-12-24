using ODC.Modules.Notifications.Notifications.Commands.DeleteNotification;
using ODC.Modules.Notifications.Notifications.Commands.DeleteReadNotifications;
using ODC.Modules.Notifications.Notifications.Commands.MarkAllNotificationsRead;
using ODC.Modules.Notifications.Notifications.Commands.MarkNotificationRead;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Modules.Notifications.Notifications.Queries.GetNotification;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Notifications.Notifications.Endpoints;

/// <summary>
/// The person's own notifications.
/// </summary>
internal static class NotificationsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/notifications</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapNotifications(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/notifications")
            .WithTags("Notifications")
            .MapEndpoint<ListNotificationsEndpoint>()
            .MapEndpoint<CountUnreadNotificationsEndpoint>()
            .MapEndpoint<GetNotificationEndpoint>()
            .MapEndpoint<MarkNotificationReadEndpoint>()
            .MapEndpoint<MarkAllNotificationsReadEndpoint>()
            .MapEndpoint<DeleteNotificationEndpoint>()
            .MapEndpoint<DeleteReadNotificationsEndpoint>();
}

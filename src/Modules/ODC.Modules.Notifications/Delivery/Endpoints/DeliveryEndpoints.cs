using ODC.Modules.Notifications.Delivery.Commands.Unsubscribe;
using ODC.Modules.Notifications.Delivery.Commands.UpdateNotificationSettings;
using ODC.Modules.Notifications.Delivery.Queries.GetNotificationSettings;
using ODC.Modules.Notifications.Delivery.Queries.OpenUnsubscribePage;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Notifications.Delivery.Endpoints;

/// <summary>
/// How the person is told of notifications outside the cabinet.
/// </summary>
internal static class DeliveryEndpoints
{
    /// <summary>
    /// Maps the settings and the unsubscribe links under <c>/api/v1/notifications</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapNotificationDelivery(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/notifications")
            .WithTags("Notifications")
            .MapEndpoint<GetNotificationSettingsEndpoint>()
            .MapEndpoint<UpdateNotificationSettingsEndpoint>()
            .MapEndpoint<OpenUnsubscribePageEndpoint>()
            .MapEndpoint<UnsubscribeEndpoint>();
}

using ODC.Modules.Notifications.Push.Commands.RemovePushDevice;
using ODC.Modules.Notifications.Push.Commands.RemovePushEndpoint;
using ODC.Modules.Notifications.Push.Commands.SubscribeToPush;
using ODC.Modules.Notifications.Push.Commands.TestPush;
using ODC.Modules.Notifications.Push.Queries.GetPushSettings;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Notifications.Push.Endpoints;

/// <summary>
/// The browsers a person is notified in.
/// </summary>
internal static class PushEndpoints
{
    /// <summary>
    /// Maps the browsers under <c>/api/v1/notifications/push</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapPushNotifications(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/notifications")
            .WithTags("Notifications")
            .MapEndpoint<GetPushSettingsEndpoint>()
            .MapEndpoint<SubscribeToPushEndpoint>()
            .MapEndpoint<RemovePushEndpointEndpoint>()
            .MapEndpoint<TestPushEndpoint>()
            .MapEndpoint<RemovePushDeviceEndpoint>();
}

using ODC.Modules.Notifications.Telegram.Commands.CreateTelegramInvitation;
using ODC.Modules.Notifications.Telegram.Commands.UnlinkTelegram;
using ODC.Modules.Notifications.Telegram.Queries.GetTelegramSettings;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Notifications.Telegram.Endpoints;

/// <summary>
/// The person's link with the cabinet's bot in Telegram.
/// </summary>
internal static class TelegramEndpoints
{
    /// <summary>
    /// Maps the link under <c>/api/v1/notifications/telegram</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapTelegramNotifications(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/notifications")
            .WithTags("Notifications")
            .MapEndpoint<GetTelegramSettingsEndpoint>()
            .MapEndpoint<CreateTelegramInvitationEndpoint>()
            .MapEndpoint<UnlinkTelegramEndpoint>();
}

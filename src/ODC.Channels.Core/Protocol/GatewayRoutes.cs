namespace ODC.Channels.Core.Protocol;

/// <summary>
/// The addresses of the notification gateway.
/// </summary>
public static class GatewayRoutes
{
    /// <summary>
    /// Waits for the next commands of the bot in Telegram: <see cref="UpdatesRequest"/>, answered with <see cref="UpdatesAnswer"/>.
    /// </summary>
    public const string TelegramUpdates = "/v1/telegram/updates";

    /// <summary>
    /// Sends a message of the bot in Telegram: <see cref="MessageRequest"/>, answered with <see cref="MessageAnswer"/>.
    /// </summary>
    public const string TelegramMessages = "/v1/telegram/messages";

    /// <summary>
    /// Says that the gateway answers.
    /// </summary>
    public const string Health = "/health/live";
}

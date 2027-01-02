namespace ODC.Channels.Core.Protocol;

/// <summary>
/// Why the gateway gives no result: the values of the header <c>ODC-Outcome</c>.
/// </summary>
public static class GatewayOutcomes
{
    /// <summary>
    /// 400: the request is not one of the protocol.
    /// </summary>
    public const string InvalidRequest = "invalid_request";

    /// <summary>
    /// 400: the text is empty, too long or holds a control character.
    /// </summary>
    public const string InvalidText = "invalid_text";

    /// <summary>
    /// 400: the button leads to an address the gateway does not let into a message.
    /// </summary>
    public const string InvalidButton = "invalid_button";

    /// <summary>
    /// 409: somebody waits for the commands already.
    /// </summary>
    public const string PollInProgress = "poll_in_progress";

    /// <summary>
    /// 502: Telegram did not give the commands.
    /// </summary>
    public const string TelegramUnavailable = "telegram_unavailable";

    /// <summary>
    /// 503: as many messages as allowed are under way.
    /// </summary>
    public const string Busy = "gateway_busy";
}

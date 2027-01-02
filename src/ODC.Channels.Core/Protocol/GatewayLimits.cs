namespace ODC.Channels.Core.Protocol;

/// <summary>
/// The limits both sides of the gateway's protocol hold.
/// </summary>
public static class GatewayLimits
{
    /// <summary>
    /// The most bytes of a request and of an answer.
    /// </summary>
    public const int MaxBody = 64 * 1024;

    /// <summary>
    /// The longest text of a message.
    /// </summary>
    public const int MaxMessageText = 1024;

    /// <summary>
    /// The longest text of a button.
    /// </summary>
    public const int MaxButtonText = 64;

    /// <summary>
    /// The longest address of a button.
    /// </summary>
    public const int MaxButtonUrl = 2048;

    /// <summary>
    /// How much of what a person wrote to a bot is passed on: a command is short.
    /// </summary>
    public const int MaxCommandText = 256;

    /// <summary>
    /// The longest kind of a chat and code of a language that is passed on.
    /// </summary>
    public const int MaxName = 35;
}

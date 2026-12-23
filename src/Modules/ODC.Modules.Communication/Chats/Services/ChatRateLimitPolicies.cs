using ODC.Modules.Communication.Chats.Options;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// The names of the rate limit policies of the chats.
/// </summary>
internal static class ChatRateLimitPolicies
{
    /// <summary>
    /// The messages a person sends to chats, forwarded ones too: at most <see cref="ChatRateLimitOptions.ChatMessages"/>
    /// requests a minute.
    /// </summary>
    public const string ChatMessages = "chat-messages";
}

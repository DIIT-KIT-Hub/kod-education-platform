using ODC.Modules.Communication.Chats.Options;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// The names of the rate limit policies of the chats.
/// </summary>
internal static class ChatRateLimitPolicies
{
    /// <summary>
    /// The messages a person sends to chats, forwarded and edited ones too: at most
    /// <see cref="ChatRateLimitOptions.ChatMessages"/> requests a minute.
    /// </summary>
    public const string ChatMessages = "chat-messages";

    /// <summary>
    /// The group chats a person creates, each of which appears in the lists of its members: at most
    /// <see cref="ChatRateLimitOptions.ChatGroups"/> an hour and <see cref="ChatRateLimitOptions.ChatGroupsPerDay"/> a day.
    /// </summary>
    public const string ChatGroups = "chat-groups";

    /// <summary>
    /// The one-to-one chats a person opens and what they change of the people and the name of a chat, which its members
    /// see at once: at most <see cref="ChatRateLimitOptions.ChatChanges"/> a minute.
    /// </summary>
    public const string ChatChanges = "chat-changes";

    /// <summary>
    /// The reactions to messages: at most <see cref="ChatRateLimitOptions.ChatReactions"/> per person in a minute.
    /// </summary>
    public const string ChatReactions = "chat-reactions";
}

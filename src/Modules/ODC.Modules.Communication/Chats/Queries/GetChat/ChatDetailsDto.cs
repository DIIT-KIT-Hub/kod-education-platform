using ODC.Modules.Communication.Chats.Domain;

namespace ODC.Modules.Communication.Chats.Queries.GetChat;

/// <summary>
/// A chat with its members.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Title">The title of a group chat.</param>
/// <param name="Members">The members, the owner first, then by name.</param>
/// <param name="LastSequence">The number of the newest message.</param>
/// <param name="MyRole">The role of the current user.</param>
/// <param name="DealRoomId">The deal room the chat belongs to: its title and members are changed there.</param>
/// <param name="IsClosed">Whether the chat takes no new messages, since its deal room is closed.</param>
public sealed record ChatDetailsDto(
    Guid Id,
    ChatKind Kind,
    string? Title,
    IReadOnlyList<ChatMemberDto> Members,
    long LastSequence,
    ChatMemberRole MyRole,
    Guid? DealRoomId,
    bool IsClosed);

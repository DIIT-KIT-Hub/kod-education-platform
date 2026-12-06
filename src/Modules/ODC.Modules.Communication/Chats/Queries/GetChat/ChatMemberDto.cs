using ODC.Modules.Communication.Chats.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.Chats.Queries.GetChat;

/// <summary>
/// A member of a chat.
/// </summary>
/// <param name="User">The person.</param>
/// <param name="Role">The role.</param>
/// <param name="Position">The primary position with its unit.</param>
/// <param name="LastReadSequence">The number of the last message the person has read ("seen").</param>
/// <param name="IsActive">Whether the account is active (a blocked person still reads nothing).</param>
/// <param name="HasLeft">Whether the person left the organization: a one-to-one chat with them is history only.</param>
public sealed record ChatMemberDto(
    UserRefDto User,
    ChatMemberRole Role,
    string? Position,
    long LastReadSequence,
    bool IsActive,
    bool HasLeft);

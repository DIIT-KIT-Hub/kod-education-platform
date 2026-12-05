using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Contracts;

/// <summary>
/// The members of a chat when the current user is one of them (the host's SignalR hub relays typing signals to them).
/// </summary>
public static class GetChatMemberIds
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="ChatId">The chat.</param>
    [RequirePermission(Permissions.Chats.Use)]
    public sealed record Query(Guid ChatId) : IQuery<IReadOnlyList<Guid>?>;
}

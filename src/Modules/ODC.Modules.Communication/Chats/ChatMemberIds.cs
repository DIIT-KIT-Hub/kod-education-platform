using ODC.Modules.Communication.Contracts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Communication.Chats;

/// <summary>
/// Answers <see cref="GetChatMemberIds"/>: the members of a chat, only to one of them.
/// </summary>
internal static class ChatMemberIds
{
    /// <summary>
    /// Handles the request.
    /// </summary>
    /// <param name="room">The shared chat rules.</param>
    internal sealed class Handler(ChatRoom room) : IRequestHandler<GetChatMemberIds.Query, IReadOnlyList<Guid>?>
    {
        /// <inheritdoc />
        public async Task<IReadOnlyList<Guid>?> HandleAsync(GetChatMemberIds.Query request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (room.Me is not { } me)
            {
                return null;
            }

            var members = await room.MemberIdsAsync(request.ChatId, cancellationToken);
            return members.Contains(me) ? members : null;
        }
    }
}

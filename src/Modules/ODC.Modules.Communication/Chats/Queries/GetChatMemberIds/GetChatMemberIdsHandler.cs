using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Platform.Messaging;

namespace ODC.Modules.Communication.Chats.Queries.GetChatMemberIds;

/// <summary>
/// Handles the request: the people who hear of the chat (<see cref="ChatAudience"/>), told only to one of them. The caller is
/// judged by the same rule as everybody else and by the databases, not by the permissions of the request: a live
/// connection keeps those it was opened with, so a person whose right to the chats was taken away since still seems to
/// hold it there.
/// </summary>
/// <param name="room">The shared chat rules.</param>
internal sealed class GetChatMemberIdsHandler(ChatService room) : IRequestHandler<GetChatMemberIdsQuery, IReadOnlyList<Guid>?>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>?> HandleAsync(GetChatMemberIdsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (room.Me is not { } me)
        {
            return null;
        }

        var audience = await room.GetAudienceAsync(request.ChatId, cancellationToken);
        return audience.Contains(me) ? audience : null;
    }
}

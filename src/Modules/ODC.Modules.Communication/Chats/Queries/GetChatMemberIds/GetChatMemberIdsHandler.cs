using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Platform.Messaging;

namespace ODC.Modules.Communication.Chats.Queries.GetChatMemberIds;

/// <summary>
/// Handles the request.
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

        return (await room.GetMemberIdsAsync(request.ChatId, cancellationToken)).Contains(me)
            ? await room.GetAudienceAsync(request.ChatId, cancellationToken)
            : null;
    }
}

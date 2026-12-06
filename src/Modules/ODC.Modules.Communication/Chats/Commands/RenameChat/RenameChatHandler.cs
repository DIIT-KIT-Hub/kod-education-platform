using ODC.Modules.Communication.Chats.Domain;
using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Chats.Commands.RenameChat;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="room">The shared chat rules.</param>
internal sealed class RenameChatHandler(ChatRoom room) : IRequestHandler<RenameChatCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RenameChatCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var title = request.Title;
        Task<ChatRoom.ChatChange?> Rename(Chat chat, Guid actor)
        {
            chat.Rename(title);
            return Task.FromResult<ChatRoom.ChatChange?>(new ChatRoom.ChatChange(ChatEvent.Renamed, chat.Title, []));
        }

        var result = await room.ChangeAsync(chatId, Rename, cancellationToken);
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}

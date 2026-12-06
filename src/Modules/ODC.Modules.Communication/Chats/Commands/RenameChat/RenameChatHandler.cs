using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.RenameChat;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="room">The shared chat rules.</param>
internal sealed class RenameChatHandler(ChatService room) : IRequestHandler<RenameChatCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RenameChatCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var title = request.Title;
        Task<ChatService.ChatChange?> RenameChatAsync(Chat chat, Guid actor)
        {
            chat.Rename(title);
            return Task.FromResult<ChatService.ChatChange?>(new ChatService.ChatChange(ChatEvent.Renamed, chat.Title, []));
        }

        var result = await room.UpdateChatAsync(chatId, RenameChatAsync, cancellationToken);
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}

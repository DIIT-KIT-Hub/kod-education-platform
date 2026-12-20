using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.AddChatMembers;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="timeProvider">The clock.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class AddChatMembersHandler(TimeProvider timeProvider, ChatService room) : IRequestHandler<AddChatMembersCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(AddChatMembersCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var userIds = request.UserIds;
        ArgumentNullException.ThrowIfNull(userIds, nameof(request));
        var invalid = await room.CheckPeopleAsync(userIds, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        async Task<ChatService.ChatChange?> AddMembersAsync(Chat chat, Guid actor)
        {
            var added = chat.AddMembers(userIds, timeProvider.GetUtcNow());
            if (added.Count == 0)
            {
                return null;
            }

            await room.AdmitPeopleAsync(added, cancellationToken);
            return new ChatService.ChatChange(ChatEvent.MembersAdded, await room.GetNamesAsync(added, cancellationToken), []);
        }

        var result = await room.UpdateChatAsync(chatId, AddMembersAsync, cancellationToken);
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}

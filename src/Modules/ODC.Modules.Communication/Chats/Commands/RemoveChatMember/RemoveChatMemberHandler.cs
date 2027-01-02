using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.RemoveChatMember;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class RemoveChatMemberHandler(OrganizationDbContext db, ChatService room) : IRequestHandler<RemoveChatMemberCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveChatMemberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var userId = request.UserId;
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var members = await room.GetMemberIdsAsync(chatId, cancellationToken);
        if (!members.Contains(me))
        {
            return ChatService.NotFound();
        }

        if (members.Count == 1 && userId == me)
        {
            // The last member leaves: nothing of the chat is kept.
            var chat = await db.Chats.FirstAsync(c => c.Id == chatId, cancellationToken);
            if (chat.Kind != ChatKind.Group)
            {
                return Error.Validation(Texts.T("Це можна зробити лише в груповому чаті."));
            }

            if (chat.DealRoomId is not null)
            {
                return ChatService.KeptByRoom();
            }

            await room.DeleteChatAsync(chat, [userId], cancellationToken);
            return Result.Success();
        }

        var details = userId == me ? null : await room.GetNamesAsync([userId], cancellationToken);
        Task<ChatService.ChatChange?> RemoveMemberAsync(Chat chat, Guid actor)
        {
            chat.RemoveMember(actor, userId);
            return Task.FromResult<ChatService.ChatChange?>(new ChatService.ChatChange(userId == me ? ChatEvent.MemberLeft : ChatEvent.MemberRemoved, details, [userId]));
        }

        var result = await room.UpdateChatAsync(chatId, RemoveMemberAsync, cancellationToken);
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}

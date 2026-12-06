using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Communication.Chats.Commands.RemoveChatMember;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class RemoveChatMemberHandler(OrganizationDbContext db, ChatRoom room) : IRequestHandler<RemoveChatMemberCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveChatMemberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var userId = request.UserId;
        if (room.Me is not { } me)
        {
            return ChatRoom.NotFound();
        }

        var members = await room.MemberIdsAsync(chatId, cancellationToken);
        if (!members.Contains(me))
        {
            return ChatRoom.NotFound();
        }

        if (members.Count == 1 && userId == me)
        {
            // The last member leaves: nothing of the chat is kept.
            var chat = await db.Chats.FirstAsync(c => c.Id == chatId, cancellationToken);
            if (chat.Kind != ChatKind.Group)
            {
                return Error.Validation(Texts.T("Це можна зробити лише в груповому чаті."));
            }

            await room.RemoveChatAsync(chat, [userId], cancellationToken);
            return Result.Success();
        }

        var details = userId == me ? null : await room.NamesAsync([userId], cancellationToken);
        Task<ChatRoom.ChatChange?> Remove(Chat chat, Guid actor)
        {
            chat.RemoveMember(actor, userId);
            return Task.FromResult<ChatRoom.ChatChange?>(new ChatRoom.ChatChange(userId == me ? ChatEvent.MemberLeft : ChatEvent.MemberRemoved, details, [userId]));
        }

        var result = await room.ChangeAsync(chatId, Remove, cancellationToken);
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}

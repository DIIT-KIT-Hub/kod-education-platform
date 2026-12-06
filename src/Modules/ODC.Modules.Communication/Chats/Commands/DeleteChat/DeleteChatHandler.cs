using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Communication.Chats.Commands.DeleteChat;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class DeleteChatHandler(OrganizationDbContext db, ChatRoom room) : IRequestHandler<DeleteChatCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteChatCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        if (room.Me is not { } me)
        {
            return ChatRoom.NotFound();
        }

        var chat = await db.Chats.Include(static c => c.Members).FirstOrDefaultAsync(c => c.Id == chatId, cancellationToken);
        if (chat?.MemberOf(me) is not { } member)
        {
            return ChatRoom.NotFound();
        }

        if (chat.Kind == ChatKind.Group && member.Role != ChatMemberRole.Owner)
        {
            return Error.Forbidden(Texts.T("Видалити груповий чат для всіх може лише його власник."));
        }

        await room.RemoveChatAsync(chat, [.. chat.Members.Select(static m => m.UserId)], cancellationToken);
        return Result.Success();
    }
}

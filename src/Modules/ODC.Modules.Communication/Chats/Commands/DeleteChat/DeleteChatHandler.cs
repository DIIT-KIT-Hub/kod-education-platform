using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.DeleteChat;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class DeleteChatHandler(OrganizationDbContext db, ChatService room) : IRequestHandler<DeleteChatCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteChatCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var chat = await db.Chats.Include(static c => c.Members).FirstOrDefaultAsync(c => c.Id == chatId, cancellationToken);
        if (chat?.MemberOf(me) is not { } member)
        {
            return ChatService.NotFound();
        }

        if (chat.DealRoomId is not null)
        {
            return ChatService.KeptByRoom();
        }

        if (chat.Kind == ChatKind.Group && member.Role != ChatMemberRole.Owner)
        {
            return Error.Forbidden(Texts.T("Видалити груповий чат для всіх може лише його власник."));
        }

        await room.DeleteChatAsync(chat, [.. chat.Members.Select(static m => m.UserId)], cancellationToken);
        return Result.Success();
    }
}

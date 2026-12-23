using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.HideChatMessage;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="events">Delivers changes to the members' pages.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class HideChatMessageHandler(OrganizationDbContext db, IChatEvents events, TimeProvider timeProvider, ChatService room) : IRequestHandler<HideChatMessageCommand, Result<ChatMessageDto>>
{
    /// <inheritdoc />
    public async Task<Result<ChatMessageDto>> HandleAsync(HideChatMessageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var messageId = request.MessageId;
        if (room.Me is not { } me || !(await room.GetMemberIdsAsync(chatId, cancellationToken)).Contains(me))
        {
            return ChatService.NotFound();
        }

        var kind = await db.ChatMessages
            .Where(m => m.Id == messageId && m.ChatId == chatId)
            .Select(static m => (ChatMessageKind?)m.Kind)
            .FirstOrDefaultAsync(cancellationToken);
        if (kind is null)
        {
            return Error.NotFound(Texts.T("Повідомлення не знайдено."));
        }

        if (kind != ChatMessageKind.Text)
        {
            return Error.Validation(Texts.T("Це повідомлення не можна видалити."));
        }

        if (!await db.HiddenChatMessages.AnyAsync(h => h.MessageId == messageId && h.UserId == me, cancellationToken))
        {
            db.HiddenChatMessages.Add(new HiddenChatMessage(chatId, messageId, me, timeProvider.GetUtcNow()));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception))
            {
                // Another page of the user hid it at the same moment.
                db.DiscardChanges();
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception))
            {
                // The message, or its chat, was deleted meanwhile.
                db.DiscardChanges();
                return Error.NotFound(Texts.T("Повідомлення не знайдено."));
            }
        }

        // The user's other pages replace the message with the placeholder too.
        var placeholder = (await room.GetMessagesAsync(db.ChatMessages.Where(m => m.Id == messageId), me, cancellationToken))[0];
        events.MessageChanged([me], placeholder);
        return placeholder;
    }
}

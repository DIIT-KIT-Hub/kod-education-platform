using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ReactToChatMessage;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class ReactToChatMessageHandler(OrganizationDbContext db, TimeProvider timeProvider, ChatService room) : IRequestHandler<ReactToChatMessageCommand, Result<ChatMessageDto>>
{
    /// <inheritdoc />
    public async Task<Result<ChatMessageDto>> HandleAsync(ReactToChatMessageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var messageId = request.MessageId;
        var kind = request.Kind;
        if (room.Me is not { } me || !(await room.GetMemberIdsAsync(chatId, cancellationToken)).Contains(me))
        {
            return ChatService.NotFound();
        }

        if (!Enum.IsDefined(kind)
            || !await db.ChatMessages.AnyAsync(m => m.Id == messageId && m.ChatId == chatId && m.Kind == ChatMessageKind.Text && !m.IsDeleted, cancellationToken))
        {
            return Error.NotFound(Texts.T("Повідомлення не знайдено."));
        }

        var existing = await db.ChatReactions.FirstOrDefaultAsync(r => r.MessageId == messageId && r.UserId == me, cancellationToken);
        if (existing is null)
        {
            db.ChatReactions.Add(new ChatReaction(messageId, me, kind, timeProvider.GetUtcNow()));
        }
        else if (existing.Kind == kind)
        {
            db.ChatReactions.Remove(existing);
        }
        else
        {
            existing.Change(kind, timeProvider.GetUtcNow());
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception))
        {
            // A double click from two tabs: the other request has already saved the reaction.
            db.DiscardChanges();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception))
        {
            // The message, or its chat, was deleted meanwhile.
            db.DiscardChanges();
            return Error.NotFound(Texts.T("Повідомлення не знайдено."));
        }

        return await room.PublishChangedMessageAsync(chatId, messageId, cancellationToken);
    }
}

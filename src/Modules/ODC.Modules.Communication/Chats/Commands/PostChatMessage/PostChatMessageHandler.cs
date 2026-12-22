using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.PostChatMessage;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="sanitizer">Cleans the HTML of messages.</param>
/// <param name="events">Delivers changes to the members' pages.</param>
/// <param name="domainEvents">Raises the new messages (the notification of the members).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class PostChatMessageHandler(OrganizationDbContext db, IRichTextSanitizer sanitizer, IChatEvents events, DomainEvents domainEvents, TimeProvider timeProvider, ChatService room) : IRequestHandler<PostChatMessageCommand, Result<ChatMessageDto>>
{
    /// <inheritdoc />
    public async Task<Result<ChatMessageDto>> HandleAsync(PostChatMessageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var message = request.Message;
        ArgumentNullException.ThrowIfNull(message, nameof(request));
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        if (message.ClientId == Guid.Empty)
        {
            return Error.Validation(Texts.T("Не вдалося надіслати повідомлення. Оновіть сторінку та спробуйте ще раз."));
        }

        var members = await room.GetMemberIdsAsync(chatId, cancellationToken);
        if (!members.Contains(me))
        {
            return ChatService.NotFound();
        }

        if (await room.CheckOpenAsync(chatId, cancellationToken) is { } closed)
        {
            return closed;
        }

        // A message resent after a lost answer is already there.
        if (await room.FindSentMessageAsync(chatId, me, message.ClientId, cancellationToken) is { } sent)
        {
            return sent;
        }

        // The space of the files is held until the message that names them is saved (audit RATE-01).
        var reserved = await room.ReserveAsync(me, message.Files, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        var body = sanitizer.SanitizeMessage(message.Body ?? string.Empty);
        var text = sanitizer.ToText(body);
        var stored = new List<string>();
        List<Guid> saving = [];
        var committed = false;
        try
        {
            var attachments = await room.SaveAttachmentsAsync(message.Files, stored, cancellationToken);
            if (!attachments.IsSuccess)
            {
                await room.DeleteFilesAsync(stored, cancellationToken);
                return attachments.Error;
            }

            for (var attempt = 1; ; attempt++)
            {
                var chat = await db.Chats.FirstAsync(c => c.Id == chatId, cancellationToken);
                var member = await db.ChatMembers.FirstOrDefaultAsync(m => m.ChatId == chatId && m.UserId == me, cancellationToken);
                if (member is null)
                {
                    await room.DeleteFilesAsync(stored, cancellationToken);
                    return ChatService.NotFound();
                }

                var added = new ChatMessage(chatId, chat.NextSequence(timeProvider.GetUtcNow()), me, message.ClientId, body, text, attachments.Value);
                db.ChatMessages.Add(added);
                member.MarkRead(added.Sequence);
                saving = [added.Id];
                try
                {
                    // Written into the outbox by this very save (review R4-N04); a failed save takes it away with the
                    // message, and the next attempt raises it again.
                    domainEvents.Raise(new ChatMessagesPosted(chatId, me, added.Id));
                    await db.SaveChangesAsync(cancellationToken);
                    committed = true;
                }
                catch (DbUpdateException exception) when (attempt < ChatService.SendAttempts && ChatService.IsNumberTaken(exception))
                {
                    // Another message took the number: number this one again.
                    db.DiscardChanges();
                    continue;
                }
                catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException)
                {
                    // The same message sent twice at once: the other request saved it.
                    db.DiscardChanges();
                    if (await room.FindSentMessageAsync(chatId, me, message.ClientId, cancellationToken) is { } twin)
                    {
                        await room.DeleteFilesAsync(stored, cancellationToken);
                        return twin;
                    }

                    throw;
                }

                var dto = (await room.GetMessagesAsync(db.ChatMessages.Where(m => m.Id == added.Id), null, cancellationToken))[0];
                var recipients = await room.GetAudienceAsync(chatId, cancellationToken);
                events.MessageAdded(recipients, dto);

                return dto;
            }
        }
        catch (DomainException exception) when (!committed)
        {
            await room.DeleteMessageFilesAsync(saving, stored);
            return Error.Validation(exception.Message);
        }
        catch when (!committed)
        {
            // Only files of messages that were not saved go; after the commit the messages keep them.
            await room.DeleteMessageFilesAsync(saving, stored);
            throw;
        }
    }
}

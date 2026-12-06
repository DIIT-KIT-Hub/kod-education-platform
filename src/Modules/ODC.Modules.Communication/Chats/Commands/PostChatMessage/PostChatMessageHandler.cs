using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Contracts;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel;
using ODC.SharedKernel.Localization;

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
internal sealed class PostChatMessageHandler(OrganizationDbContext db, IRichTextSanitizer sanitizer, IChatEvents events, DomainEvents domainEvents, TimeProvider timeProvider, ChatRoom room) : IRequestHandler<PostChatMessageCommand, Result<ChatMessageDto>>
{
    /// <inheritdoc />
    public async Task<Result<ChatMessageDto>> HandleAsync(PostChatMessageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var message = request.Message;
        ArgumentNullException.ThrowIfNull(message);
        if (room.Me is not { } me)
        {
            return ChatRoom.NotFound();
        }

        if (message.ClientId == Guid.Empty)
        {
            return Error.Validation(Texts.T("Повідомлення не має ідентифікатора."));
        }

        var members = await room.MemberIdsAsync(chatId, cancellationToken);
        if (!members.Contains(me))
        {
            return ChatRoom.NotFound();
        }

        // A message resent after a lost answer is already there.
        if (await room.FindSentAsync(chatId, me, message.ClientId, cancellationToken) is { } sent)
        {
            return sent;
        }

        var body = sanitizer.SanitizeMessage(message.Body ?? string.Empty);
        var text = sanitizer.ToText(body);
        var stored = new List<string>();
        List<Guid> saving = [];
        var committed = false;
        try
        {
            var attachments = await room.StoreAsync(message.Files, stored, cancellationToken);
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
                    return ChatRoom.NotFound();
                }

                var added = new ChatMessage(chatId, chat.NextSequence(timeProvider.GetUtcNow()), me, message.ClientId, body, text, attachments.Value);
                db.ChatMessages.Add(added);
                member.MarkRead(added.Sequence);
                saving = [added.Id];
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    committed = true;
                }
                catch (DbUpdateException exception) when (attempt < ChatRoom.SendAttempts && ChatRoom.NumberTaken(exception))
                {
                    // Another message took the number: number this one again.
                    db.DiscardChanges();
                    continue;
                }
                catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException)
                {
                    // The same message sent twice at once: the other request saved it.
                    db.DiscardChanges();
                    if (await room.FindSentAsync(chatId, me, message.ClientId, cancellationToken) is { } twin)
                    {
                        await room.DeleteFilesAsync(stored, cancellationToken);
                        return twin;
                    }

                    throw;
                }

                var dto = (await room.LoadAsync(db.ChatMessages.Where(m => m.Id == added.Id), null, cancellationToken))[0];
                var recipients = await room.MemberIdsAsync(chatId, cancellationToken);
                events.MessageAdded(recipients, dto);

                domainEvents.Raise(new ChatMessagesPosted(chatId, me, added.Id));
                return dto;
            }
        }
        catch (DomainException exception) when (!committed)
        {
            await room.DiscardFilesAsync(saving, stored);
            return Error.Validation(exception.Message);
        }
        catch when (!committed)
        {
            // Only files of messages that were not saved go; after the commit the messages keep them.
            await room.DiscardFilesAsync(saving, stored);
            throw;
        }
    }
}

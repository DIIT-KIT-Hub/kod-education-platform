using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ForwardChatMessages;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="events">Delivers changes to the members' pages.</param>
/// <param name="domainEvents">Raises the new messages (the notification of the members).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class ForwardChatMessagesHandler(OrganizationDbContext db, IChatEvents events, DomainEvents domainEvents, TimeProvider timeProvider, ChatService room) : IRequestHandler<ForwardChatMessagesCommand, Result<IReadOnlyList<ChatMessageDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ChatMessageDto>>> HandleAsync(ForwardChatMessagesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var sourceChatId = request.SourceChatId;
        var messageIds = request.MessageIds;
        ArgumentNullException.ThrowIfNull(messageIds, nameof(request));
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var ids = messageIds.Distinct().ToList();
        if (ids.Count == 0 || ids.Count > ChatService.MaxForwarded)
        {
            return Error.Validation(Texts.T("Оберіть від 1 до {0} повідомлень.", ChatService.MaxForwarded));
        }

        // Both chats must be the user's; only messages the user still sees can be forwarded.
        var cleared = await db.ChatMembers
            .Where(m => m.ChatId == sourceChatId && m.UserId == me)
            .Select(static m => (long?)m.ClearedSequence)
            .FirstOrDefaultAsync(cancellationToken);
        if (cleared is null || !(await room.GetMemberIdsAsync(chatId, cancellationToken)).Contains(me))
        {
            return ChatService.NotFound();
        }

        if (await room.CheckOpenAsync(chatId, cancellationToken) is { } closed)
        {
            return closed;
        }

        var originals = await db.ChatMessages
            .AsNoTracking()
            .Include(static m => m.Attachments)
            .Where(m => m.ChatId == sourceChatId
                && ids.Contains(m.Id)
                && m.Kind == ChatMessageKind.Text
                && !m.IsDeleted
                && m.Sequence > cleared.Value
                && !db.Set<HiddenChatMessage>().Any(h => h.MessageId == m.Id && h.UserId == me))
            .OrderBy(static m => m.Sequence)
            .ToListAsync(cancellationToken);
        if (originals.Count != ids.Count)
        {
            return Error.Validation(Texts.T("Деякі з цих повідомлень не можна переслати."));
        }

        var stored = new List<string>();
        List<Guid> saving = [];
        var committed = false;
        try
        {
            var copies = new List<List<ChatService.ChatAttachmentCopy>>();
            foreach (var original in originals)
            {
                var copied = new List<ChatService.ChatAttachmentCopy>();
                foreach (var attachment in original.Attachments.OrderBy(static a => a.Position))
                {
                    var key = await room.CopyFileAsync(attachment.StorageKey, stored, cancellationToken);
                    var thumbnail = attachment.ThumbnailKey is { } small ? await room.CopyFileAsync(small, stored, cancellationToken) : null;
                    copied.Add(new ChatService.ChatAttachmentCopy(attachment, key, thumbnail));
                }

                copies.Add(copied);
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

                var added = new List<ChatMessage>();
                for (var i = 0; i < originals.Count; i++)
                {
                    var original = originals[i];
                    var attachments = copies[i].ConvertAll(static c => c.ToAttachment());
                    var message = new ChatMessage(chatId, chat.NextSequence(timeProvider.GetUtcNow()), me, Guid.NewGuid(), original.Body, original.Text, attachments);
                    message.MarkForwarded(original.ForwardedFromId ?? original.AuthorId);
                    db.ChatMessages.Add(message);
                    added.Add(message);
                }

                member.MarkRead(added[^1].Sequence);
                saving = added.ConvertAll(static m => m.Id);
                try
                {
                    // Written into the outbox by this very save (review R4-N04).
                    domainEvents.Raise(new ChatMessagesPosted(chatId, me, added[^1].Id));
                    await db.SaveChangesAsync(cancellationToken);
                    committed = true;
                }
                catch (DbUpdateException exception) when (attempt < ChatService.SendAttempts && ChatService.IsNumberTaken(exception))
                {
                    // Another message took a number: number these again.
                    db.DiscardChanges();
                    continue;
                }

                var addedIds = added.ConvertAll(static m => m.Id);
                var dtos = await room.GetMessagesAsync(db.ChatMessages.Where(m => addedIds.Contains(m.Id)).OrderBy(static m => m.Sequence), null, cancellationToken);
                var recipients = await room.GetMemberIdsAsync(chatId, cancellationToken);
                foreach (var dto in dtos)
                {
                    events.MessageAdded(recipients, dto);
                }

                return dtos;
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

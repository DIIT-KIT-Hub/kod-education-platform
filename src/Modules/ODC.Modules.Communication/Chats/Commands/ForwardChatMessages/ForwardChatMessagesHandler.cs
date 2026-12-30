using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Attachments.Services;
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
/// Forwards messages: the new ones name the stored files of the originals (nothing is copied, so forwarding takes no disk
/// space: audit RATE-01), and a file goes with the last message that names it.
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
        if (ids.Count == 0 || ids.Count > ForwardChatMessagesRequestDto.MaxMessages)
        {
            return Error.Validation(Texts.T("Оберіть від 1 до {0} повідомлень.", ForwardChatMessagesRequestDto.MaxMessages));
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

        for (var attempt = 1; ; attempt++)
        {
            var again = attempt > 1;
            Result<List<Guid>> forwarded;
            try
            {
                forwarded = await ModelRules.InTransactionAsync(
                    db,
                    async ct =>
                    {
                        // Another message took a number, or the connection failed: nothing of the attempt before counts.
                        if (again)
                        {
                            db.DiscardChanges();
                        }

                        again = true;
                        return await CopyAsync(request, ids, me, cleared.Value, ct);
                    },
                    async (saved, ct) => saved.IsSuccess && await db.ChatMessages.AnyAsync(m => m.Id == saved.Value[0], ct),
                    cancellationToken);
            }
            catch (DbUpdateException exception) when (attempt < ChatService.SendAttempts && ChatService.IsNumberTaken(exception))
            {
                continue;
            }
            catch (DomainException exception)
            {
                return Error.Validation(exception.Message);
            }

            if (!forwarded.IsSuccess)
            {
                return forwarded.Error;
            }

            var added = forwarded.Value;
            var dtos = await room.GetMessagesAsync(db.ChatMessages.Where(m => added.Contains(m.Id)).OrderBy(static m => m.Sequence), null, cancellationToken);
            var recipients = await room.GetAudienceAsync(chatId, cancellationToken);
            foreach (var dto in dtos)
            {
                events.MessageAdded(recipients, dto);
            }

            return dtos;
        }
    }

    /// <summary>
    /// Writes the new messages over the files of the original ones (inside the transaction). The attachments of the
    /// originals are locked against their deletion until the commit, so a stored file a new message names is there: a
    /// deletion under way at the same moment waits and then finds the file still named
    /// (<see cref="ChatService.DeleteUnusedFilesAsync"/>), and one that came first leaves nothing to forward.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="ids">The messages to forward.</param>
    /// <param name="me">The current user.</param>
    /// <param name="cleared">The number up to which the user cleared the history of the source chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifiers of the new messages, or the refusal.</returns>
    private async Task<Result<List<Guid>>> CopyAsync(ForwardChatMessagesCommand request, List<Guid> ids, Guid me, long cleared, CancellationToken cancellationToken)
    {
        await room.LockAttachmentsAsync(request.SourceChatId, ids, cancellationToken);
        var originals = await db.ChatMessages
            .AsNoTracking()
            .Include(static m => m.Attachments)
            .Where(m => m.ChatId == request.SourceChatId
                && ids.Contains(m.Id)
                && m.Kind == ChatMessageKind.Text
                && !m.IsDeleted
                && m.Sequence > cleared
                && !db.Set<HiddenChatMessage>().Any(h => h.MessageId == m.Id && h.UserId == me))
            .OrderBy(static m => m.Sequence)
            .ToListAsync(cancellationToken);
        if (originals.Count != ids.Count)
        {
            return Error.Validation(Texts.T("Деякі з цих повідомлень не можна переслати."));
        }

        var files = originals.SelectMany(static m => m.Attachments).ToList();
        if (files.Sum(static a => a.Size) > AttachmentRules.MaxMessageSize)
        {
            return Error.Validation(Texts.T("Разом файли пересланих повідомлень перевищують {0} МБ. Перешліть їх частинами.", AttachmentRules.MaxMessageSize / 1024 / 1024));
        }

        if (await room.CheckSharedFilesAsync(me, files, cancellationToken) is { } full)
        {
            return full;
        }

        var chat = await db.Chats.FirstAsync(c => c.Id == request.ChatId, cancellationToken);
        var member = await db.ChatMembers.FirstOrDefaultAsync(m => m.ChatId == request.ChatId && m.UserId == me, cancellationToken);
        if (member is null)
        {
            return ChatService.NotFound();
        }

        var added = new List<ChatMessage>();
        foreach (var original in originals)
        {
            var attachments = original.Attachments.OrderBy(static a => a.Position).Select(static a => a.Share()).ToList();
            var message = new ChatMessage(request.ChatId, chat.NextSequence(timeProvider.GetUtcNow()), me, Guid.NewGuid(), original.Body, original.Text, attachments);
            message.MarkForwarded(original.ForwardedFromId ?? original.AuthorId);
            db.ChatMessages.Add(message);
            added.Add(message);
        }

        member.MarkRead(added[^1].Sequence);

        // Written into the outbox by this very save (review R4-N04).
        domainEvents.Raise(new ChatMessagesPosted(request.ChatId, me, added[^1].Id));
        await db.SaveChangesAsync(cancellationToken);
        return added.ConvertAll(static m => m.Id);
    }
}

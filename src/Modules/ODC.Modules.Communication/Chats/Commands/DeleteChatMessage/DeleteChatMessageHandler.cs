using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.DeleteChatMessage;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="room">The shared chat rules.</param>
/// <param name="domainEvents">Tells that the message is no more.</param>
internal sealed class DeleteChatMessageHandler(OrganizationDbContext db, ChatService room, DomainEvents domainEvents) : IRequestHandler<DeleteChatMessageCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteChatMessageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var messageId = request.MessageId;
        for (var attempt = 1; ; attempt++)
        {
            var found = await room.GetOwnMessageAsync(chatId, messageId, Texts.T("Видаляти можна лише власні повідомлення."), cancellationToken);
            if (!found.IsSuccess)
            {
                return found.Error;
            }

            IReadOnlyList<ChatAttachment> removed;
            try
            {
                removed = found.Value.Delete();
            }
            catch (DomainException exception)
            {
                return Error.Validation(exception.Message);
            }

            db.ChatAttachments.RemoveRange(removed);
            db.ChatReactions.RemoveRange(await db.ChatReactions.Where(r => r.MessageId == messageId).ToListAsync(cancellationToken));

            // What a notification quotes of the message goes with it (audit OBJ-07).
            domainEvents.Raise(new ContentDeleted(messageId));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < ChatService.SendAttempts)
            {
                // Changed or deleted from another page meanwhile: decided again on the message as it is.
                db.DiscardChanges();
                continue;
            }

            // A forwarded message may still name the files (audit RATE-01).
            await room.DeleteUnusedFilesAsync(removed, cancellationToken);

            var published = await room.PublishChangedMessageAsync(chatId, messageId, cancellationToken);
            return published.IsSuccess ? Result.Success() : published.Error;
        }
    }
}

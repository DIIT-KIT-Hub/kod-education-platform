using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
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
internal sealed class DeleteChatMessageHandler(OrganizationDbContext db, ChatService room) : IRequestHandler<DeleteChatMessageCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteChatMessageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var messageId = request.MessageId;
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
        await db.SaveChangesAsync(cancellationToken);
        await room.DeleteFilesAsync(removed.SelectMany(static a => new[] { a.StorageKey, a.ThumbnailKey }).OfType<string>(), cancellationToken);

        var published = await room.PublishChangedMessageAsync(chatId, messageId, cancellationToken);
        return published.IsSuccess ? Result.Success() : published.Error;
    }
}

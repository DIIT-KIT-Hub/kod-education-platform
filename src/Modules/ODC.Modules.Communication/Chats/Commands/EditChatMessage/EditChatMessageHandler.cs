using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.EditChatMessage;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="sanitizer">Cleans the HTML of messages.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class EditChatMessageHandler(OrganizationDbContext db, IRichTextSanitizer sanitizer, TimeProvider timeProvider, ChatService room) : IRequestHandler<EditChatMessageCommand, Result<ChatMessageDto>>
{
    /// <inheritdoc />
    public async Task<Result<ChatMessageDto>> HandleAsync(EditChatMessageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var messageId = request.MessageId;
        var body = request.Body;
        var found = await room.GetOwnMessageAsync(chatId, messageId, Texts.T("Редагувати можна лише власні повідомлення."), cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        try
        {
            var html = sanitizer.SanitizeMessage(body ?? string.Empty);
            found.Value.Edit(html, sanitizer.ToText(html), timeProvider.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }

        return await room.PublishChangedMessageAsync(chatId, messageId, cancellationToken);
    }
}

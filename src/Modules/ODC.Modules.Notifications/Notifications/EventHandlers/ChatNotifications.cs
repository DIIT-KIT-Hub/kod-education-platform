using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the members of a chat about new messages: one unread notification per chat collects them until it is read. A message whose
/// text changed is quoted as it is now.
/// </summary>
/// <param name="facts">Reads the chat and the message (the Communication module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class ChatNotifications(ICommunicationFacts facts, INotifier notifier) : IDomainEventHandler<ChatMessagesPosted>, IDomainEventHandler<ChatMessageEdited>
{
    /// <inheritdoc />
    public async Task HandleAsync(ChatMessagesPosted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var chatId = domainEvent.ChatId;
        if (await facts.GetChatMessageAsync(chatId, domainEvent.AuthorId, domainEvent.LastMessageId, cancellationToken) is not { } message)
        {
            return;
        }

        var draft = new NotificationDraft(NotificationKind.ChatMessage, domainEvent.AuthorId, chatId, message.Title, message.Text.Length > 0 ? message.Text : null, $"/chats/{chatId}") { Collect = true, SourceId = domainEvent.LastMessageId };
        await notifier.NotifyAsync(draft, message.Members, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(ChatMessageEdited domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        // The new text only for the chat's audience of this moment: whoever was taken out of the chat, left the organization
        // or lost the right to chats since they were told keeps no quotation (review R4-D01). A message that is gone has
        // neither a text nor readers.
        var quotation = await facts.GetChatQuotationAsync(domainEvent.ChatId, domainEvent.MessageId, cancellationToken);
        await notifier.RequoteAsync(domainEvent.MessageId, quotation?.Text, quotation?.Readers ?? [], cancellationToken);
    }
}

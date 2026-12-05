using ODC.Web.Messaging;
using ODC.Web.Modules.Communication.Contracts;
using ODC.Web.Modules.Notifications.Domain;

namespace ODC.Web.Modules.Notifications.Reactions;

/// <summary>
/// Tells the members of a chat about new messages: one unread notification per chat collects them until it is read.
/// </summary>
/// <param name="facts">Reads the chat and the message (the Communication module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class ChatNotifications(ICommunicationFacts facts, INotifier notifier) : IDomainEventHandler<ChatMessagesPosted>
{
    /// <inheritdoc />
    public async Task HandleAsync(ChatMessagesPosted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var chatId = domainEvent.ChatId;
        if (await facts.ChatMessageAsync(chatId, domainEvent.AuthorId, domainEvent.LastMessageId, cancellationToken) is not { } message)
        {
            return;
        }

        var draft = new NotificationDraft(NotificationKind.ChatMessage, domainEvent.AuthorId, chatId, message.Title, message.Text.Length > 0 ? message.Text : null, $"/chats/{chatId}") { Collect = true };
        await notifier.NotifyAsync(draft, message.Members, cancellationToken);
    }
}

using ODC.Modules.Notifications.Contracts.Events;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Marks the unread notifications about something read when the user has seen it (opened the document, the request or
/// the discussion of an article, read the chat to the end) or it is gone for them.
/// </summary>
/// <param name="notifier">Marks the notifications.</param>
internal sealed class SeenItems(INotifier notifier) : IDomainEventHandler<ItemSeen>
{
    /// <inheritdoc />
    public Task HandleAsync(ItemSeen domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return notifier.MarkReadAsync(domainEvent.UserId, domainEvent.ItemId, cancellationToken);
    }
}

using ODC.Modules.Notifications.Contracts.Events;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Deletes the notifications about something that is no more (a deleted document, article or chat): their link would open
/// «not found», and an unread one would keep the badge. A document or a chat has them in its own organization, an article
/// (the cabinet's own) in any.
/// </summary>
/// <param name="notifier">Deletes the notifications.</param>
internal sealed class DeletedItems(INotifier notifier) : IDomainEventHandler<ItemDeleted>
{
    /// <inheritdoc />
    public Task HandleAsync(ItemDeleted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return notifier.ForgetAsync(domainEvent.ItemId, cancellationToken);
    }
}

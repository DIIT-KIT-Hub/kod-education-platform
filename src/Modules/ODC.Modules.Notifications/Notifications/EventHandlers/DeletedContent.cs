using ODC.Modules.Notifications.Contracts.Events;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Erases what notifications quote of a text that is no more (a chat message or a comment deleted for everyone) or no
/// longer meant for them (a signer taken off the route). The notification itself stays: it tells what happened then.
/// </summary>
/// <param name="notifier">Erases the texts.</param>
internal sealed class DeletedContent(INotifier notifier) : IDomainEventHandler<ContentDeleted>, IDomainEventHandler<ItemWithheld>
{
    /// <inheritdoc />
    public Task HandleAsync(ContentDeleted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return notifier.EraseContentAsync(domainEvent.ContentId, cancellationToken);
    }

    /// <inheritdoc />
    public Task HandleAsync(ItemWithheld domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return notifier.EraseForAsync(domainEvent.ItemId, domainEvent.UserIds, cancellationToken);
    }
}

using ODC.SharedKernel.Events;

namespace ODC.Modules.Notifications.Contracts.Events;

/// <summary>
/// A document, a news article or a chat was deleted for everyone: what told people about it leads nowhere now. The
/// modules raise it before the save that deletes the item, and the Notifications module deletes every notification about it.
/// </summary>
/// <param name="ItemId">The document, article or chat.</param>
[IntegrationEvent("notifications.item-deleted")]
public sealed record ItemDeleted(Guid ItemId) : IIntegrationEvent;

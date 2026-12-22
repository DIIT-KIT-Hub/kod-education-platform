using ODC.SharedKernel.Events;

namespace ODC.Modules.Notifications.Contracts.Events;

/// <summary>
/// Something no longer concerns some people (signers taken off the route of a document): raised before the save that
/// decides it, and the Notifications module erases what their notifications quote of it (audit OBJ-07).
/// </summary>
/// <param name="ItemId">The document.</param>
/// <param name="UserIds">The people.</param>
[IntegrationEvent("notifications.item-withheld")]
public sealed record ItemWithheld(Guid ItemId, IReadOnlyList<Guid> UserIds) : IIntegrationEvent;

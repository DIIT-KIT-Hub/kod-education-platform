using ODC.SharedKernel.Events;

namespace ODC.Modules.Notifications.Contracts.Events;

/// <summary>
/// A chat message or a comment under the news was deleted for everyone while its chat or article stays: the modules raise
/// it before the save that deletes it, and the Notifications module erases the start of its text wherever a notification
/// quotes it (audit OBJ-07).
/// </summary>
/// <param name="ContentId">The message or the comment.</param>
[IntegrationEvent("notifications.content-deleted")]
public sealed record ContentDeleted(Guid ContentId) : IIntegrationEvent;

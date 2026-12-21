using ODC.SharedKernel.Events;

namespace ODC.Modules.Notifications.Contracts.Events;

/// <summary>
/// A user has seen a document, a request, the discussion of a news article or a chat (read to the end), or it is gone for them: whatever told them about
/// it is done. The modules raise it after their change, and the Notifications module marks the person's notifications
/// about the item read once the request succeeded (an in-process domain event: a lost one only leaves a notification
/// unread).
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="ItemId">The document, request, article or chat.</param>
public sealed record ItemSeen(Guid UserId, Guid ItemId) : IDomainEvent;

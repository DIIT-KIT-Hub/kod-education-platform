using ODC.SharedKernel.Events;

namespace ODC.Modules.Communication.Contracts.Events;

/// <summary>
/// Somebody wrote (or forwarded) messages to a chat.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="AuthorId">The writer.</param>
/// <param name="LastMessageId">The newest of the new messages.</param>
[IntegrationEvent("communication.chat-messages-posted")]
public sealed record ChatMessagesPosted(Guid ChatId, Guid AuthorId, Guid LastMessageId) : IIntegrationEvent;

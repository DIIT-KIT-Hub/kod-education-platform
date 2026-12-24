using ODC.SharedKernel.Events;

namespace ODC.Modules.Communication.Contracts.Events;

/// <summary>
/// The author of a chat message changed its text: whatever quotes the message reads it again. The event carries neither
/// text, so the removed one stays nowhere, and the order of two edits does not matter.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="MessageId">The message.</param>
[IntegrationEvent("communication.chat-message-edited")]
public sealed record ChatMessageEdited(Guid ChatId, Guid MessageId) : IIntegrationEvent;

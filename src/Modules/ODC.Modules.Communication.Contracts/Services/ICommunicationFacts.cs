using ODC.Modules.Communication.Contracts.Dtos;

namespace ODC.Modules.Communication.Contracts.Services;

/// <summary>
/// What other modules may know of the chats of the organization of the scope.
/// </summary>
public interface ICommunicationFacts
{
    /// <summary>
    /// Reads a new chat message for the notification about it.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="authorId">The author of the message.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when the chat or the message is gone.</returns>
    Task<ChatMessageFactsDto?> GetChatMessageAsync(Guid chatId, Guid authorId, Guid messageId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the text of a chat message as it is now, for the notifications that quote it, with the people who may still
    /// read it: an edited text is no word for whoever was taken out of the chat since they were told (review R4-D01).
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The text and its readers, or <see langword="null"/> when the message is gone or is not of that chat.</returns>
    Task<ChatQuotationFactsDto?> GetChatQuotationAsync(Guid chatId, Guid messageId, CancellationToken cancellationToken);
}

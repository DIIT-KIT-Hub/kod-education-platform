using ODC.Modules.Communication.Contracts.Dtos;

namespace ODC.Modules.Communication.Contracts.Services;

/// <summary>
/// What other modules may know of the chats and news of the organization of the scope.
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
    /// Reads a reply in the discussion of an article for the notification about it.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The reply.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when the article or the reply is gone.</returns>
    Task<NewsReplyFactsDto?> GetNewsReplyAsync(Guid articleId, Guid commentId, CancellationToken cancellationToken);
}

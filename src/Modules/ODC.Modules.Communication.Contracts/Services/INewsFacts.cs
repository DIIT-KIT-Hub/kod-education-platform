using ODC.Modules.Communication.Contracts.Dtos;

namespace ODC.Modules.Communication.Contracts.Services;

/// <summary>
/// What other modules may know of the cabinet's news (master database).
/// </summary>
public interface INewsFacts
{
    /// <summary>
    /// Reads a reply in the discussion of an article for the notification about it.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="commentId">The reply.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when the article or the reply is gone.</returns>
    Task<NewsReplyFactsDto?> GetReplyAsync(Guid articleId, Guid commentId, CancellationToken cancellationToken);
}

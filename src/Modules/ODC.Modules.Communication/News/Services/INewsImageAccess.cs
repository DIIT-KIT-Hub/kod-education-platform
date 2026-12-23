namespace ODC.Modules.Communication.News.Services;

/// <summary>
/// Tells whether the current user may read the article a news image belongs to (the images ask, the news answer).
/// </summary>
internal interface INewsImageAccess
{
    /// <summary>
    /// Determines whether the current user may read an article.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanSeeAsync(Guid articleId, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether an article is published: every signed-in person sees its images then.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it is.</returns>
    Task<bool> IsPublishedAsync(Guid articleId, CancellationToken cancellationToken);
}

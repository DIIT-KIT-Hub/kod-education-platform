namespace ODC.Platform.Shared.Media;

/// <summary>
/// Tells whether the current user may read the article a news image belongs to (the news feature answers).
/// </summary>
public interface INewsImageAccess
{
    /// <summary>
    /// Determines whether the current user may read an article.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanSeeAsync(Guid articleId, CancellationToken cancellationToken);
}

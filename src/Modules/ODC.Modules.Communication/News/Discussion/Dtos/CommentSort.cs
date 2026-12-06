namespace ODC.Modules.Communication.News.Discussion.Dtos;

/// <summary>
/// The order of the comment threads under an article.
/// </summary>
public enum CommentSort
{
    /// <summary>
    /// The threads with the most reactions and replies first, then in the order they were written.
    /// </summary>
    Best,

    /// <summary>
    /// The newest threads first.
    /// </summary>
    Newest,

    /// <summary>
    /// The oldest threads first (the discussion in the order it happened).
    /// </summary>
    Oldest,
}

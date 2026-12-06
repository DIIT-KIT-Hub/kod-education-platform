using ODC.SharedKernel.Events;

namespace ODC.Modules.Communication.Contracts.Events;

/// <summary>
/// Somebody commented on a news article or answered a comment.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="CommentId">The new comment.</param>
/// <param name="AuthorId">The writer.</param>
/// <param name="ParentAuthorId">The author of the comment answered, or <see langword="null"/> for a comment on the article.</param>
[IntegrationEvent("communication.news-comment-posted")]
public sealed record NewsCommentPosted(Guid ArticleId, Guid CommentId, Guid AuthorId, Guid? ParentAuthorId) : IIntegrationEvent;

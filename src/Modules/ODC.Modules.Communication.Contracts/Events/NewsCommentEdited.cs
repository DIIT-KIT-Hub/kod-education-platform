using ODC.SharedKernel.Events;

namespace ODC.Modules.Communication.Contracts.Events;

/// <summary>
/// The author of a comment under the news changed its text: whatever quotes the comment reads it again. The event carries
/// neither text, so the removed one stays nowhere, and the order of two edits does not matter.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="CommentId">The comment.</param>
[IntegrationEvent("communication.news-comment-edited")]
public sealed record NewsCommentEdited(Guid ArticleId, Guid CommentId) : IIntegrationEvent;

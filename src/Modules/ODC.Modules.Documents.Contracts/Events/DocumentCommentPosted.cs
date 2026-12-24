using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// Someone commented on a document. The event carries identifiers only; the text stays with the comment.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="CommentId">The comment.</param>
/// <param name="AuthorId">Who wrote it.</param>
[IntegrationEvent("documents.comment-posted")]
public sealed record DocumentCommentPosted(Guid DocumentId, Guid CommentId, Guid AuthorId) : IIntegrationEvent;

using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Comments.Commands.DeleteDocumentComment;

/// <summary>
/// Deletes a comment to a document: one's own, or anybody's by whoever manages the document.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="CommentId">The comment.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record DeleteDocumentCommentCommand(Guid DocumentId, Guid CommentId) : ICommand<Result>;

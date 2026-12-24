using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Comments.Commands.EditDocumentComment;

/// <summary>
/// Changes one's own comment to a document.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="CommentId">The comment.</param>
/// <param name="Body">The new text.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record EditDocumentCommentCommand(Guid DocumentId, Guid CommentId, string Body) : ICommand<Result>;

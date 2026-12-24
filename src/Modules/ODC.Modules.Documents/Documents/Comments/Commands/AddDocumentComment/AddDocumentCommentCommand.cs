using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;

/// <summary>
/// Adds a comment to a document.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Body">The plain text.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record AddDocumentCommentCommand(Guid DocumentId, string Body) : ICommand<Result<Guid>>;

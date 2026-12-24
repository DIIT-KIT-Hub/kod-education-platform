using ODC.Modules.Documents.Documents.Comments.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Comments.Queries.ListDocumentComments;

/// <summary>
/// A page of the comments of a document the user reads.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Page">The page (from 1).</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListDocumentCommentsQuery(Guid DocumentId, int Page = 1) : IQuery<Result<DocumentCommentsDto>>;

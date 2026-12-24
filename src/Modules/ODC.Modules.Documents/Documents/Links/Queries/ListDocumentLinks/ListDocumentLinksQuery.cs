using ODC.Modules.Documents.Documents.Links.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;

/// <summary>
/// The links of a document to the documents the current user sees; one they do not see is neither listed nor counted.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListDocumentLinksQuery(Guid DocumentId) : IQuery<Result<DocumentLinksDto>>;

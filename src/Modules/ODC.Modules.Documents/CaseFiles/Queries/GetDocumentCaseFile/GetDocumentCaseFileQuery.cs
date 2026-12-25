using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDocumentCaseFile;

/// <summary>
/// The case a document lies in and what the user may do about it.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentCaseFileQuery(Guid DocumentId) : IQuery<Result<DocumentCaseFileDto>>;

using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentQuery(Guid Id) : IQuery<Result<DocumentDetailsDto>>;

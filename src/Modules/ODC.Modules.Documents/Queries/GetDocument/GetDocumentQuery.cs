using ODC.Modules.Documents.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Queries.GetDocument;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentQuery(Guid Id) : IQuery<Result<DocumentDetailsDto>>;

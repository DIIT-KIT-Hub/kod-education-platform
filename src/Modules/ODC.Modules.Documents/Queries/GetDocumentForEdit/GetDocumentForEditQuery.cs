using ODC.Modules.Documents.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// A document as the editor shows it.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record GetDocumentForEditQuery(Guid Id) : IQuery<Result<DocumentEditModelDto>>;

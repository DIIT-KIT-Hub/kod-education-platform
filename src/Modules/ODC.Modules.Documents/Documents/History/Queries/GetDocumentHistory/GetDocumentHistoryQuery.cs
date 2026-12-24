using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;

/// <summary>
/// The history of a document the user may open.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentHistoryQuery(Guid Id) : IQuery<Result<DocumentHistoryDto>>;

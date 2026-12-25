using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetDocumentAcquaintance;

/// <summary>
/// Reads the acquaintance with a document for its card: what the person is asked, and every round for whoever keeps them.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentAcquaintanceQuery(Guid DocumentId) : IQuery<Result<DocumentAcquaintanceDto>>;

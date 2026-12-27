using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;

/// <summary>
/// The long-term copies of a document the user sees.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetLongTermCopiesQuery(Guid DocumentId) : IQuery<Result<DocumentLongTermCopiesDto>>;

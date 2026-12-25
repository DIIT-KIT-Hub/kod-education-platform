using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;

/// <summary>
/// Reads the head of a round's sheet: the document, the numbers and what its keeper may do.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record GetAcquaintanceSheetQuery(Guid DocumentId, Guid RoundId) : IQuery<Result<AcquaintanceSheetDto>>;

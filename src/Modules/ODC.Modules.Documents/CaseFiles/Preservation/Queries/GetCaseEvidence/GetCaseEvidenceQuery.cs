using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Queries.GetCaseEvidence;

/// <summary>
/// The evidence record of a case the user keeps.
/// </summary>
/// <param name="Id">The case.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record GetCaseEvidenceQuery(Guid Id) : IQuery<Result<CaseEvidenceDto>>;

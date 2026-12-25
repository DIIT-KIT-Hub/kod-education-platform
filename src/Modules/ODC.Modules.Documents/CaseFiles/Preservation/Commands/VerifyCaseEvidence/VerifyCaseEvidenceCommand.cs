using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Commands.VerifyCaseEvidence;

/// <summary>
/// Verifies the evidence record of a case against the stored files.
/// </summary>
/// <param name="Id">The case.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record VerifyCaseEvidenceCommand(Guid Id) : ICommand<Result<CaseEvidenceCheckDto>>;

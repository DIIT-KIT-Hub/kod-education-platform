using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Commands.IssueAcquaintanceStatement;

/// <summary>
/// Makes the statement a person signs to acknowledge a document.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
/// <param name="FileSha256">The digest of the file they were shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record IssueAcquaintanceStatementCommand(Guid DocumentId, Guid RoundId, string FileSha256) : ICommand<Result<AcquaintanceStatementDto>>;

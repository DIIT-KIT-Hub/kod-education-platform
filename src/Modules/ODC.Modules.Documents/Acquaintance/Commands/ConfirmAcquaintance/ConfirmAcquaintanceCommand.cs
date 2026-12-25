using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;

/// <summary>
/// Confirms that the person has read a document a round brought to their notice.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
/// <param name="FileSha256">The digest of the file they were shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ConfirmAcquaintanceCommand(Guid DocumentId, Guid RoundId, string FileSha256) : ICommand<Result>;

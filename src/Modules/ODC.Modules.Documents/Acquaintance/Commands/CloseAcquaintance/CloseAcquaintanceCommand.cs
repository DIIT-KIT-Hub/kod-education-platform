using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Commands.CloseAcquaintance;

/// <summary>
/// Closes a round: nobody is asked any more, and whoever has not acknowledged the document loses the access it gave.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record CloseAcquaintanceCommand(Guid DocumentId, Guid RoundId) : ICommand<Result>;

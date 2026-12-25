using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Commands.RemindAcquaintance;

/// <summary>
/// Reminds the people of a round who have not acknowledged the document, once a day at most.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record RemindAcquaintanceCommand(Guid DocumentId, Guid RoundId) : ICommand<Result>;

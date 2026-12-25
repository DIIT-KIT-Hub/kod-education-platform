using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.ResendInvitation;

/// <summary>
/// Sends an invited person a new code; the former one opens nothing from then on.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="InvitationId">The invitation.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ResendInvitationCommand(Guid DocumentId, Guid InvitationId) : ICommand<Result>;

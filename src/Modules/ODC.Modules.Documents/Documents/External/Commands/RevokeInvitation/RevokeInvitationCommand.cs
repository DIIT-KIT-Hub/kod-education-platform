using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.RevokeInvitation;

/// <summary>
/// Ends an invitation: its code opens nothing from then on. The person stays on the route until the author withdraws the
/// document and changes it.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="InvitationId">The invitation.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record RevokeInvitationCommand(Guid DocumentId, Guid InvitationId) : ICommand<Result>;

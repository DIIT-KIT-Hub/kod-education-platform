using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.RevokeScimConnection;

/// <summary>
/// Revokes a connection: its token works no more, the accounts it created stay as they are.
/// </summary>
/// <param name="Id">The connection.</param>
[RequirePermission(Permissions.Users.Manage)]
public sealed record RevokeScimConnectionCommand(Guid Id) : ICommand<Result>;

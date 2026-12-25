using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.CreateScimConnection;

/// <summary>
/// Creates a provisioning connection of this organization.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="UnitId">The unit new people work in.</param>
/// <param name="RoleId">Their role.</param>
/// <param name="LifetimeDays">For how many days the token works.</param>
[RequirePermission(Permissions.Users.Manage)]
[RequiresStepUp]
public sealed record CreateScimConnectionCommand(string Name, Guid UnitId, Guid RoleId, int LifetimeDays) : ICommand<Result<ScimTokenDto>>;

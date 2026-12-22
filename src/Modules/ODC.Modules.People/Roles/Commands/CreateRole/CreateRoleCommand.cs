using ODC.Modules.People.Roles.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles.Commands.CreateRole;

/// <summary>
/// The request.
/// </summary>
/// <param name="Role">The new role.</param>
[RequirePermission(Permissions.Roles.Manage)]
[RequiresStepUp]
public sealed record CreateRoleCommand(RoleFormDto Role) : ICommand<Result<Guid>>;

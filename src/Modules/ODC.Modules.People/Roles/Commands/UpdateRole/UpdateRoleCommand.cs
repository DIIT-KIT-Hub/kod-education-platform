using ODC.Modules.People.Roles.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles.Commands.UpdateRole;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The role.</param>
/// <param name="Role">The new data.</param>
[RequirePermission(Permissions.Roles.Manage)]
[RequiresStepUp]
public sealed record UpdateRoleCommand(Guid Id, RoleFormDto Role) : ICommand<Result>;

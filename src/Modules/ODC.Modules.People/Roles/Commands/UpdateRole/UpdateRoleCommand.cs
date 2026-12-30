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
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Roles.Manage)]
[RequiresStepUp]
public sealed record UpdateRoleCommand(Guid Id, RoleFormDto Role, string? Revision = null) : ICommand<Result>;

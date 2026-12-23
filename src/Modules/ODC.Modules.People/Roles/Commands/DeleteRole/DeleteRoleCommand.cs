using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles.Commands.DeleteRole;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The role.</param>
[RequirePermission(Permissions.Roles.Manage)]
[RequiresStepUp]
public sealed record DeleteRoleCommand(Guid Id) : ICommand<Result>;

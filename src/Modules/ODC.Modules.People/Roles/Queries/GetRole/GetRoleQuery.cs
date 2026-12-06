using ODC.Modules.People.Roles.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles.Queries.GetRole;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The role.</param>
[RequirePermission(Permissions.Roles.Manage)]
public sealed record GetRoleQuery(Guid Id) : IQuery<Result<RoleDetailsDto>>;

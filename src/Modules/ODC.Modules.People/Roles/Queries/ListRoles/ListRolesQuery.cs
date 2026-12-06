using ODC.Modules.People.Roles.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles.Queries.ListRoles;

/// <summary>
/// The search, sorting and paging.
/// </summary>
[RequirePermission(Permissions.Roles.Manage)]
public sealed record ListRolesQuery : PageRequest, IQuery<Result<PagedResult<RoleListItemDto>>>;

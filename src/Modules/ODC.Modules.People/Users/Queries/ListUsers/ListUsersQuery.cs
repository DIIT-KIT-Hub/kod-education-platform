using ODC.Modules.People.Users.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Queries.ListUsers;

/// <summary>
/// The filters and paging.
/// </summary>
[RequirePermission(Permissions.Users.View)]
public sealed record ListUsersQuery : UserFilterDto, IQuery<Result<PagedResult<UserListItemDto>>>;

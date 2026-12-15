using ODC.Modules.People.Users.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Queries.ListUsers;

/// <summary>
/// The request.
/// </summary>
/// <param name="Filter">The filters and paging.</param>
/// <param name="TaxNumber">
/// The exact taxpayer number (РНОКПП) the accounts hold, confirmed or not, or <see langword="null"/>: only a platform
/// administrator searches by it (review R2-V03).
/// </param>
[RequirePermission(Permissions.Users.View)]
public sealed record ListUsersQuery(UserFilterDto Filter, string? TaxNumber = null) : IQuery<Result<PagedResult<UserListItemDto>>>;

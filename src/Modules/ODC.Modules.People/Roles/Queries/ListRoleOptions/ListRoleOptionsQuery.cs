using ODC.Modules.People.Roles.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles.Queries.ListRoleOptions;

/// <summary>
/// The request.
/// </summary>
[RequirePermission(Permissions.Users.View, Permissions.Users.Import)]
public sealed record ListRoleOptionsQuery : IQuery<IReadOnlyList<RoleOptionDto>>;

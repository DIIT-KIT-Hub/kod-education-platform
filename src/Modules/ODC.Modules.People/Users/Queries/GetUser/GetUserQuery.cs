using ODC.Modules.People.Users.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Queries.GetUser;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The account.</param>
[RequirePermission(Permissions.Users.View)]
public sealed record GetUserQuery(Guid Id) : IQuery<Result<UserDetailsDto>>;

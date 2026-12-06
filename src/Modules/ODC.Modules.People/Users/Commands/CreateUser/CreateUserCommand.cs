using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.CreateUser;

/// <summary>
/// The request.
/// </summary>
/// <param name="User">The new account.</param>
[RequirePermission(Permissions.Users.Manage)]
public sealed record CreateUserCommand(SaveUserCommand User) : ICommand<Result<Guid>>;

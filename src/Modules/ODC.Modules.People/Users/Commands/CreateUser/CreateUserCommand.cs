using ODC.Modules.People.Users.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.CreateUser;

/// <summary>
/// The request.
/// </summary>
/// <param name="User">The new account.</param>
[RequirePermission(Permissions.Users.Manage)]
[RequiresStepUp]
public sealed record CreateUserCommand(UserFormDto User) : ICommand<Result<Guid>>;

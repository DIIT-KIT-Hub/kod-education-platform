using ODC.Modules.People.Users.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.UpdateUser;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="User">The new data.</param>
[RequirePermission(Permissions.Users.Manage)]
[RequiresStepUp]
public sealed record UpdateUserCommand(Guid Id, UserFormDto User) : ICommand<Result>;

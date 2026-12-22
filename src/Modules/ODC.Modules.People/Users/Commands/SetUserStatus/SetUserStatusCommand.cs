using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.SetUserStatus;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="IsActive">Whether the account may sign in.</param>
[RequirePermission(Permissions.Users.Manage)]
[RequiresStepUp]
public sealed record SetUserStatusCommand(Guid Id, bool IsActive) : ICommand<Result>;

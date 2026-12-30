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
/// <param name="Revision">The revision the change was made from (<see cref="Services.UserDirectory.RevisionOf"/>);
/// <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Users.Manage)]
[RequiresStepUp]
public sealed record UpdateUserCommand(Guid Id, UserFormDto User, string? Revision = null) : ICommand<Result>;

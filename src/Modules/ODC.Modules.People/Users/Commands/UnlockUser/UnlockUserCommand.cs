using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.UnlockUser;

/// <summary>
/// The request. It gives whoever guesses the codes of the account a fresh allowance, so it needs a fresh confirmation with a
/// second factor (review SF-3), unlike ending the sessions.
/// </summary>
/// <param name="Id">The account.</param>
[RequirePermission(Permissions.Users.Security)]
[RequiresStepUp]
public sealed record UnlockUserCommand(Guid Id) : ICommand<Result>;

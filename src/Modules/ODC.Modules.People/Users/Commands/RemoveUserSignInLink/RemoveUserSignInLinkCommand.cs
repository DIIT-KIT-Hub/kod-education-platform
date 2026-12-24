using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.RemoveUserSignInLink;

/// <summary>
/// Detaches an account from a provider; it changes a way into somebody's account, so it needs a fresh confirmation with a
/// second factor.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="Provider">The provider's name in the links.</param>
[RequirePermission(Permissions.Users.Security)]
[RequiresStepUp]
public sealed record RemoveUserSignInLinkCommand(Guid Id, string Provider) : ICommand<Result>;

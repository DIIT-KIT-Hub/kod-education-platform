using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.RemoveSignInLink;

/// <summary>
/// The person detaches their account from a provider; a fresh confirmation with a second factor comes first, as before the
/// removal of a passkey.
/// </summary>
/// <param name="Provider">The provider's name in the links.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
[RequiresStepUp]
public sealed record RemoveSignInLinkCommand(string Provider) : ICommand<Result>;

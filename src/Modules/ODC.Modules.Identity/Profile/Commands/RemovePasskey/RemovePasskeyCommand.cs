using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.RemovePasskey;

/// <summary>
/// The person removes one of their passkeys; a fresh confirmation with a second factor comes first (audit AUTH-04), so a
/// stolen session cannot take the owner's way in away.
/// </summary>
/// <param name="Id">The passkey.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
[RequiresStepUp]
public sealed record RemovePasskeyCommand(Guid Id) : ICommand<Result>;

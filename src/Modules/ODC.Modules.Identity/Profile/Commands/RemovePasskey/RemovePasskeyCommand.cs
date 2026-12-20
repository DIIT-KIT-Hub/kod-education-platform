using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.RemovePasskey;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The passkey.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record RemovePasskeyCommand(Guid Id) : ICommand<Result>;

using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.StartAddingPasskey;

/// <summary>
/// The request.
/// </summary>
/// <param name="AuthenticatorCode">The current code of the authenticator app.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record StartAddingPasskeyCommand(string AuthenticatorCode) : ICommand<Result<PasskeyOptionsDto>>;

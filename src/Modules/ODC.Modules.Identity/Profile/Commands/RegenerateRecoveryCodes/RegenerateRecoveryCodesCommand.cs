using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;

/// <summary>
/// The request.
/// </summary>
/// <param name="AuthenticatorCode">The current code of the authenticator app.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record RegenerateRecoveryCodesCommand(string AuthenticatorCode) : ICommand<Result<IReadOnlyList<string>>>;

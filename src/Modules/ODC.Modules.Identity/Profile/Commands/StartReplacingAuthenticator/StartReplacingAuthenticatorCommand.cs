using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;

/// <summary>
/// The person begins moving their second factor to a new authenticator (audit AUTH-01).
/// </summary>
/// <param name="Code">The current code of the former authenticator, or a recovery code when it is lost.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record StartReplacingAuthenticatorCommand(string Code) : ICommand<Result<AuthenticatorDraftDto>>;

using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmStepUp;

/// <summary>
/// The person confirms with the code of their authenticator that it is them (audit AUTH-01).
/// </summary>
/// <param name="SignInId">The sign-in of the request: only it is confirmed.</param>
/// <param name="AuthenticatorCode">The current code of the authenticator app.</param>
[NoPermission("The person's own sign-in: the handler confirms only theirs.")]
public sealed record ConfirmStepUpCommand(Guid SignInId, string AuthenticatorCode) : ICommand<Result>;

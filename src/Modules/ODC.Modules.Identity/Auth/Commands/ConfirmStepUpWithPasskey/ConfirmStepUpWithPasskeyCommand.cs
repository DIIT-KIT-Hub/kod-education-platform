using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmStepUpWithPasskey;

/// <summary>
/// The person confirms with a passkey that it is them (audit AUTH-01).
/// </summary>
/// <param name="SignInId">The sign-in of the request: only it is confirmed.</param>
/// <param name="Credential">The browser's answer as JSON.</param>
[NoPermission("The person's own sign-in: the handler confirms only theirs.")]
public sealed record ConfirmStepUpWithPasskeyCommand(Guid SignInId, string Credential) : ICommand<Result>;

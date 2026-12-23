using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;

/// <summary>
/// The pending user enters the code e-mailed before a new authenticator is connected after a reset (audit AUTH-02).
/// </summary>
/// <param name="Token">The token the code came with.</param>
/// <param name="Code">The code as typed.</param>
[NoPermission("The sign-in: nobody is signed in yet.")]
public sealed record ConfirmAuthenticatorCodeCommand(string Token, string Code) : ICommand<Result>;

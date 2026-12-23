using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;

/// <summary>
/// The pending user asks for the code that lets a new authenticator be connected after a reset (audit AUTH-02).
/// </summary>
/// <param name="PreviousToken">The token of the code the browser holds, or <see langword="null"/>.</param>
[NoPermission("The sign-in: nobody is signed in yet.")]
public sealed record SendAuthenticatorCodeCommand(string? PreviousToken) : ICommand<Result<AuthenticatorCodeSentDto>>;

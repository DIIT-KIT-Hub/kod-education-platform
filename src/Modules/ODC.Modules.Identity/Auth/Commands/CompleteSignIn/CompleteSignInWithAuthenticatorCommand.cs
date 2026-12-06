using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// A code of the authenticator app.
/// </summary>
/// <param name="Code">The code.</param>
/// <param name="RememberMe">Whether the sign-in survives the browser session.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record CompleteSignInWithAuthenticatorCommand(string? Code, bool RememberMe) : ICommand<Result>;

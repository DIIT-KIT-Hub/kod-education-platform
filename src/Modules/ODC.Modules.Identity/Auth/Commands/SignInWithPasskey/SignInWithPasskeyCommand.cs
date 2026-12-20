using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;

/// <summary>
/// The request.
/// </summary>
/// <param name="Credential">The browser's answer as JSON.</param>
/// <param name="RememberMe">Whether the sign-in survives the browser session.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record SignInWithPasskeyCommand(string Credential, bool RememberMe) : ICommand<Result>;

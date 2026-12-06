using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// A recovery code instead of the authenticator.
/// </summary>
/// <param name="Code">The recovery code.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record CompleteSignInWithRecoveryCodeCommand(string? Code) : ICommand<Result>;

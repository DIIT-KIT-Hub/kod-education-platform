using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.ChangePassword;

/// <summary>
/// Changes the password of the signed-in person. Only after a fresh confirmation (review SF-6): whoever found an open
/// session and knew the password could otherwise take the account over without the second factor.
/// </summary>
/// <param name="CurrentPassword">The current password.</param>
/// <param name="NewPassword">The new password (Identity validators, breached-password check).</param>
[NoPermission("A step of the sign-in or of the own account.")]
[RequiresStepUp]
public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand<Result>;

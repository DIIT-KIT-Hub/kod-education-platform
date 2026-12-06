using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.ChangePassword;

/// <summary>
/// The request.
/// </summary>
/// <param name="CurrentPassword">The current password.</param>
/// <param name="NewPassword">The new password (Identity validators, breached-password check).</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand<Result>;

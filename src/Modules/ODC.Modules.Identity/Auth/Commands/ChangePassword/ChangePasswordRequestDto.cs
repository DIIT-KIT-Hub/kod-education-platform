namespace ODC.Modules.Identity.Auth.Commands.ChangePassword;

/// <summary>
/// A password change of the signed-in user.
/// </summary>
/// <param name="CurrentPassword">The current password.</param>
/// <param name="NewPassword">The new password.</param>
public sealed record ChangePasswordRequestDto(string CurrentPassword, string NewPassword);

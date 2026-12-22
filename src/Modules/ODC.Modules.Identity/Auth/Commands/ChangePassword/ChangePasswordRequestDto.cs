using System.ComponentModel.DataAnnotations;
using ODC.Platform.Infrastructure.Identity.Passwords;

namespace ODC.Modules.Identity.Auth.Commands.ChangePassword;

/// <summary>
/// A password change of the signed-in user.
/// </summary>
/// <param name="CurrentPassword">The current password.</param>
/// <param name="NewPassword">The new password.</param>
public sealed record ChangePasswordRequestDto(
    [Display(Name = "Поточний пароль")][MaxLength(PasswordSecurityOptions.LongestMaximum)] string CurrentPassword,
    [Display(Name = "Новий пароль")][MaxLength(PasswordSecurityOptions.LongestMaximum)] string NewPassword);

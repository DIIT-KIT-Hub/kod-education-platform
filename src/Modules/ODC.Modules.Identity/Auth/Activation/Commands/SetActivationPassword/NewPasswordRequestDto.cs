using System.ComponentModel.DataAnnotations;
using ODC.Platform.Infrastructure.Identity.Passwords;

namespace ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;

/// <summary>
/// The password the owner chooses when activating the account.
/// </summary>
/// <param name="NewPassword">The new password.</param>
public sealed record NewPasswordRequestDto([Display(Name = "Новий пароль")][MaxLength(PasswordSecurityOptions.LongestMaximum)] string NewPassword);

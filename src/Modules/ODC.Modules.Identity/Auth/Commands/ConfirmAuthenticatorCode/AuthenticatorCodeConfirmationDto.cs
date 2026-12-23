using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Profile.Services;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;

/// <summary>
/// The code e-mailed before a new authenticator is connected after a reset.
/// </summary>
/// <param name="Token">The token the code came with.</param>
/// <param name="Code">The code as typed.</param>
public sealed record AuthenticatorCodeConfirmationDto([Display(Name = "Запит на підтвердження")][Required][MaxLength(EmailConfirmations.MaxTokenLength)] string Token, [Display(Name = "Код")][Required][MaxLength(64)] string Code);

using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;

/// <summary>
/// The first code of the new authenticator.
/// </summary>
/// <param name="Token">The token <c>POST /api/v1/profile/authenticator</c> answered.</param>
/// <param name="Code">The code.</param>
public sealed record NewAuthenticatorRequestDto([Display(Name = "Запит на підтвердження")][Required][MaxLength(4096)] string Token, [Display(Name = "Код")][Required][MaxLength(16)] string Code);

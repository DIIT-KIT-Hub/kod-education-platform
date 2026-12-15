using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Profile.Commands.ConfirmEmail;

/// <summary>
/// The code that confirms the account's address.
/// </summary>
/// <param name="Token">The token <c>POST /api/v1/profile/email/code</c> answered.</param>
/// <param name="Code">The code from the e-mail.</param>
public sealed record ConfirmEmailRequestDto([Display(Name = "Запит на підтвердження")][Required][MaxLength(4096)] string Token, [Display(Name = "Код")][Required][MaxLength(16)] string Code);

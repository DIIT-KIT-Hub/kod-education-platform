using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Profile.Services;

namespace ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;

/// <summary>
/// A request for a new code confirming the account's address (the body is optional).
/// </summary>
/// <param name="PreviousToken">The token of the code the browser holds: the new token accepts that code too, while it is in
/// force (review R1-Y03).</param>
public sealed record SendEmailConfirmationRequestDto([Display(Name = "Запит на підтвердження")][MaxLength(EmailConfirmations.MaxTokenLength)] string? PreviousToken);

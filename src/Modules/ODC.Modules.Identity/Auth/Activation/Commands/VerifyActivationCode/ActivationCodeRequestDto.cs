using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;

/// <summary>
/// The one-time code from the activation e-mail.
/// </summary>
/// <param name="Code">The code (six digits; spaces and dashes are ignored).</param>
public sealed record ActivationCodeRequestDto([Required][MaxLength(32)] string Code);

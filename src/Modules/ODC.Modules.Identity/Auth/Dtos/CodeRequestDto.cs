using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// A one-time code: an authenticator (TOTP) code or a recovery code.
/// </summary>
/// <param name="Code">The code.</param>
/// <param name="RememberMe">Whether the sign-in survives closing the browser.</param>
public sealed record CodeRequestDto([Display(Name = "Код")][MaxLength(64)] string Code, bool RememberMe);

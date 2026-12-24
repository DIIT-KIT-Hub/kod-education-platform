using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Sso.Commands.StartSso;

/// <summary>
/// Body of <c>POST /api/v1/auth/sso/{id}/start</c>.
/// </summary>
/// <param name="ReturnUrl">The page the person wanted before signing in; handed back to the client alone.</param>
/// <param name="RememberMe">Whether the sign-in is to survive closing the browser.</param>
public sealed record SsoStartRequestDto(
    [Display(Name = "Адреса повернення")][MaxLength(SsoStartRequestDto.ReturnUrlMaxLength)] string? ReturnUrl,
    bool? RememberMe)
{
    /// <summary>
    /// The longest page address: the cookie that carries it stays small.
    /// </summary>
    public const int ReturnUrlMaxLength = 1000;
}

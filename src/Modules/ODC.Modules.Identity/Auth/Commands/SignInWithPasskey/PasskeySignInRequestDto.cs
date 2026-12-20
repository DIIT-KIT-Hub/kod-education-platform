using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;

/// <summary>
/// The browser's answer to the options of a sign-in.
/// </summary>
/// <param name="Credential">The answer as JSON (<c>AuthenticationResponseJSON</c>).</param>
/// <param name="RememberMe">Whether the sign-in survives the browser session.</param>
public sealed record PasskeySignInRequestDto(
    [Display(Name = "Ключ доступу")][Required][MaxLength(PasskeySignInRequestDto.CredentialMaxLength)] string Credential,
    bool RememberMe)
{
    /// <summary>
    /// The longest answer of a browser, for a sign-in and for a new passkey.
    /// </summary>
    public const int CredentialMaxLength = 32 * 1024;
}

using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Services;

namespace ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;

/// <summary>
/// The browser's answer to the options of a sign-in.
/// </summary>
/// <param name="Credential">The answer as JSON (<c>AuthenticationResponseJSON</c>).</param>
/// <param name="RememberMe">Whether the sign-in survives the browser session.</param>
public sealed record PasskeySignInRequestDto(
    [Display(Name = "Ключ доступу")][Required][MaxLength(PasskeyCeremonies.CredentialMaxLength)] string Credential,
    bool RememberMe);

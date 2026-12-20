using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Profile.Commands.AddPasskey;

/// <summary>
/// A new passkey.
/// </summary>
/// <param name="Credential">The browser's answer as JSON (<c>RegistrationResponseJSON</c>).</param>
/// <param name="Name">The name the person gives it.</param>
public sealed record NewPasskeyRequestDto(
    [Display(Name = "Ключ доступу")][Required][MaxLength(PasskeySignInRequestDto.CredentialMaxLength)] string Credential,
    [Display(Name = "Назва ключа доступу")][Required][MaxLength(Passkey.NameMaxLength)] string Name);

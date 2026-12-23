using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmStepUpWithPasskey;

/// <summary>
/// The browser's answer to the options of a confirmation.
/// </summary>
/// <param name="Credential">The answer as JSON (<c>AuthenticationResponseJSON</c>).</param>
public sealed record PasskeyStepUpRequestDto([Display(Name = "Ключ доступу")][Required][MaxLength(PasskeySignInRequestDto.CredentialMaxLength)] string Credential);

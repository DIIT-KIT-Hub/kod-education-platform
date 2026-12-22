using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;

/// <summary>
/// A request for the code that lets a new authenticator be connected after a reset.
/// </summary>
/// <param name="PreviousToken">The token of the code the browser holds, or <see langword="null"/>.</param>
public sealed record AuthenticatorCodeRequestDto([Display(Name = "Запит на підтвердження")][MaxLength(4096)] string? PreviousToken);

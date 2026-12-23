using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;

/// <summary>
/// The proof that the owner replaces the authenticator.
/// </summary>
/// <param name="Code">The current code of the former authenticator, or a recovery code when it is lost.</param>
public sealed record AuthenticatorProofRequestDto([Display(Name = "Код")][Required][MaxLength(64)] string Code);

using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;

/// <summary>
/// A code of the authenticator app that confirms a sensitive action (step-up authentication).
/// </summary>
/// <param name="Code">The current authenticator code.</param>
public sealed record StepUpRequestDto([Display(Name = "Код")][Required][MaxLength(16)] string Code);

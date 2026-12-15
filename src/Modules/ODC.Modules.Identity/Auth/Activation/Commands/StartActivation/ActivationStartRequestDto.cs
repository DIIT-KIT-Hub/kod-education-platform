using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;

/// <summary>
/// The first step of activating an account: the e-mail the code is sent to.
/// </summary>
/// <param name="Email">The e-mail address (login).</param>
public sealed record ActivationStartRequestDto([Display(Name = "Електронна пошта")][Required][MaxLength(256)] string Email);

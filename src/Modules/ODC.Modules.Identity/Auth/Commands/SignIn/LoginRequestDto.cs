namespace ODC.Modules.Identity.Auth.Commands.SignIn;

/// <summary>
/// The password step of the sign-in.
/// </summary>
/// <param name="Email">The e-mail address.</param>
/// <param name="Password">The password.</param>
/// <param name="RememberMe">Whether the sign-in survives closing the browser.</param>
public sealed record LoginRequestDto(string Email, string Password, bool RememberMe);

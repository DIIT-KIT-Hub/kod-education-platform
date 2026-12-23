namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// The step that follows a correct password: the authenticator code, or the enrollment of an authenticator.
/// </summary>
/// <param name="Next">The next step.</param>
public sealed record LoginResponseDto(SignInStep Next);

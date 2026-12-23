namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// The step of a sign-in that follows a correct password.
/// </summary>
public enum SignInStep
{
    /// <summary>
    /// The user enters a code of the enrolled authenticator.
    /// </summary>
    TwoFactor,

    /// <summary>
    /// The user enrolls an authenticator (the first sign-in, or after an administrator reset it).
    /// </summary>
    Setup,
}

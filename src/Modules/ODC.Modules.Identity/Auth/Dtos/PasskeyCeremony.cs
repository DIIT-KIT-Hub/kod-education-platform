namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// What a passkey is being asked for.
/// </summary>
internal enum PasskeyCeremony
{
    /// <summary>
    /// A sign-in.
    /// </summary>
    SignIn = 0,

    /// <summary>
    /// A new passkey of the signed-in person.
    /// </summary>
    Registration = 1,

    /// <summary>
    /// A fresh confirmation of the signed-in person before a sensitive action.
    /// </summary>
    StepUp = 2,
}

namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// The result of checking a second factor (<see cref="Services.SignInFlow.CheckAsync"/>).
/// </summary>
internal enum SecondFactorOutcome
{
    /// <summary>
    /// The code was right: the attempt was taken back.
    /// </summary>
    Right,

    /// <summary>
    /// The code was wrong: the attempt stays counted.
    /// </summary>
    Wrong,

    /// <summary>
    /// The account is locked out (before this attempt, which was not checked, or by this wrong code).
    /// </summary>
    LockedOut,

    /// <summary>
    /// The pending sign-in ended while its code was checked (the password reset, the sessions ended, the account blocked:
    /// review R1-Z01): a right and a wrong code are answered alike, and the attempt was taken back.
    /// </summary>
    Ended,
}

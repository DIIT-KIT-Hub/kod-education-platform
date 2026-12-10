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
}

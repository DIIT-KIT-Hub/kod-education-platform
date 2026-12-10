namespace ODC.Platform.Shared.Domain.Users;

/// <summary>
/// What a wrong activation code started (<see cref="User.RecordActivationFailure"/>).
/// </summary>
public enum ActivationFailureOutcome
{
    /// <summary>
    /// It was counted; nothing else changed.
    /// </summary>
    Counted,

    /// <summary>
    /// It started a pause (<see cref="User.ActivationPausedUntil"/>).
    /// </summary>
    Paused,

    /// <summary>
    /// It reached the ceiling: from now on the account is sent only long codes (<see cref="User.LongActivationCodes"/>).
    /// </summary>
    LongCodes,
}

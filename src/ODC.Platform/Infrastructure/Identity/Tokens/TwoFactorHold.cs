namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The answer to holding a <c>2fa+jwt</c> token (<see cref="TwoFactorRedemptions.HoldAsync"/>).
/// </summary>
public enum TwoFactorHold
{
    /// <summary>
    /// This request holds the token: it may check the code.
    /// </summary>
    Held,

    /// <summary>
    /// Another request of the same pending sign-in is checking a code right now.
    /// </summary>
    Busy,

    /// <summary>
    /// The token already completed a sign-in.
    /// </summary>
    Redeemed,
}

namespace ODC.Platform.Shared.Identity;

/// <summary>
/// How a replacement of the authenticator ended.
/// </summary>
public enum AuthenticatorReplacementOutcome
{
    /// <summary>
    /// The account has the new authenticator.
    /// </summary>
    Replaced,

    /// <summary>
    /// The first code of the new authenticator was wrong, or wrong codes lock the account's second factor.
    /// </summary>
    WrongCode,

    /// <summary>
    /// The account changed since the replacement was confirmed (its key was taken already, a new password, an
    /// administrator's reset), or its save kept failing: nothing was changed.
    /// </summary>
    Superseded,
}

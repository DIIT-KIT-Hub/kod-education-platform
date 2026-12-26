namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// What became of a renewal, as the authentication server tells a web process.
/// </summary>
public enum RenewalStatus
{
    /// <summary>
    /// The sign-in goes on with a new access token.
    /// </summary>
    Renewed,

    /// <summary>
    /// The refresh token was rotated, but the signing key made no signature: the browser needs the new refresh token all the
    /// same.
    /// </summary>
    KeyUnavailable,

    /// <summary>
    /// The sign-in is over.
    /// </summary>
    Invalid,

    /// <summary>
    /// An old refresh token came back: the sign-in was ended and its owner told.
    /// </summary>
    Reused,

    /// <summary>
    /// The sign-in renews too often and goes on later.
    /// </summary>
    Limited,

    /// <summary>
    /// The sign-in is renewed only with the key of its device.
    /// </summary>
    ProofRequired,
}

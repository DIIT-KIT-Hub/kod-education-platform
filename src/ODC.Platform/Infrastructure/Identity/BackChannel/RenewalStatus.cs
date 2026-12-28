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
    /// The signing key made no signature, and nothing was rotated for this request (review R1-D01): the sign-in stands and
    /// the browser tries again. A refresh token comes with it only when another request had rotated it a moment before: the
    /// browser needs that one all the same.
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

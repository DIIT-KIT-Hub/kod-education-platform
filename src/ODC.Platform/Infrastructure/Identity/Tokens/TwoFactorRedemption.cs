namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The use of one <c>2fa+jwt</c> token (its <c>jti</c>), kept until the token expires (review I1): a request that checks
/// a second factor holds the token for a short lease, so parallel requests of one pending sign-in take turns, and the
/// completed sign-in redeems it, so the same token never completes a second one.
/// </summary>
public sealed class TwoFactorRedemption
{
    /// <summary>
    /// The longest token identifier kept.
    /// </summary>
    public const int TokenIdMaxLength = 64;

    /// <summary>
    /// Initializes a new instance of the <see cref="TwoFactorRedemption"/> class.
    /// </summary>
    /// <param name="tokenId">The token's <c>jti</c>.</param>
    /// <param name="expiresAt">The token's expiry: the row is useless after it.</param>
    /// <param name="heldUntil">The end of the current hold.</param>
    /// <param name="redeemedAt">When the token completed a sign-in, if it did.</param>
    public TwoFactorRedemption(string tokenId, DateTimeOffset expiresAt, DateTimeOffset heldUntil, DateTimeOffset? redeemedAt)
    {
        TokenId = tokenId;
        ExpiresAt = expiresAt;
        HeldUntil = heldUntil;
        RedeemedAt = redeemedAt;
    }

    /// <summary>
    /// Gets the token's <c>jti</c>.
    /// </summary>
    public string TokenId { get; private set; }

    /// <summary>
    /// Gets the token's expiry.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>
    /// Gets the end of the hold of the request checking a code (a past moment: nobody holds it).
    /// </summary>
    public DateTimeOffset HeldUntil { get; private set; }

    /// <summary>
    /// Gets when the token completed a sign-in; it is refused from then on.
    /// </summary>
    public DateTimeOffset? RedeemedAt { get; private set; }
}

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// What a web process asks the authentication server: to renew the sign-in of a refresh token a browser sent it. It has no
/// place for a proof of the device's key: a sign-in that needs one is renewed only at the authentication server itself.
/// </summary>
/// <param name="RefreshToken">The refresh token.</param>
/// <param name="ClientAddress">The browser's address: what the detection of a copied token and the audit trail go by.</param>
/// <param name="UserAgent">The browser's user agent, for the same.</param>
public sealed record RenewalRequest(string RefreshToken, string? ClientAddress, string? UserAgent)
{
    /// <summary>
    /// Names the message without its token.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => nameof(RenewalRequest);
}

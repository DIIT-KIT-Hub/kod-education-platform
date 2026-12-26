using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// What became of a renewal, whichever process did it.
/// </summary>
/// <param name="Result">What the store of the refresh tokens answered; <see cref="RefreshStatus.Invalid"/> too when the account
/// may not go on. Its security stamp is known only in the process that did the renewal.</param>
/// <param name="AccessToken">The new access token (when renewed).</param>
/// <param name="KeyUnavailable">Whether the refresh token was rotated and the signing key then made no signature.</param>
public sealed record RenewalOutcome(RefreshResult Result, string? AccessToken, bool KeyUnavailable = false)
{
    /// <summary>
    /// Names the outcome without its tokens.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => $"{nameof(RenewalOutcome)} {Result.Status}";
}

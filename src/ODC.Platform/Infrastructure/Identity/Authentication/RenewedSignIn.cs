using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// What became of a renewal (<see cref="SignInRenewal"/>).
/// </summary>
/// <param name="Outcome">What the store answered; <see cref="RefreshStatus.Invalid"/> too when the account may not go
/// on.</param>
/// <param name="Standing">The sign-in as the database told it right after the renewal, with the names of its person and the
/// security stamp it stands under (when renewed).</param>
/// <param name="Access">The new access token (when renewed).</param>
public sealed record RenewedSignIn(RefreshResult Outcome, SignInStanding? Standing = null, IssuedAccessToken? Access = null);

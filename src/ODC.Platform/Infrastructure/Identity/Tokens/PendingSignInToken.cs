namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The <c>2fa+jwt</c> token a pending sign-in came from (<see cref="JwtTokenService.ReadPendingToken"/>).
/// </summary>
/// <param name="Id">The token's <c>jti</c>.</param>
/// <param name="ExpiresAt">The token's expiry.</param>
public sealed record PendingSignInToken(string Id, DateTimeOffset ExpiresAt);

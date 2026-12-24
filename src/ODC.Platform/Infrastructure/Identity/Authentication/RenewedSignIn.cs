using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// What became of a renewal (<see cref="SignInRenewal"/>).
/// </summary>
/// <param name="Outcome">What the store answered; <see cref="RefreshStatus.Invalid"/> too when the account may not go
/// on.</param>
/// <param name="User">The person, read afresh (when renewed).</param>
/// <param name="SecurityStamp">The security stamp the sign-in stands under (when renewed).</param>
/// <param name="Access">The new access token (when renewed).</param>
public sealed record RenewedSignIn(RefreshResult Outcome, User? User = null, string? SecurityStamp = null, IssuedAccessToken? Access = null);

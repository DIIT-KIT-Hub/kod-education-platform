namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The result of presenting a refresh token to <see cref="RefreshTokenStore.RefreshAsync"/>.
/// </summary>
/// <param name="Status">The outcome.</param>
/// <param name="UserId">The user of the family, when the family is known.</param>
/// <param name="SignIn">The sign-in of the family (when refreshed, or when a proof is needed).</param>
/// <param name="SecurityStamp">The security stamp the family is bound to (when refreshed).</param>
/// <param name="Token">The refresh token the browser must keep from now on (when refreshed).</param>
/// <param name="ExpiresAt">The end of the sign-in without further activity (when refreshed).</param>
/// <param name="EndsAt">The end of its absolute lifetime (when refreshed): the cookie of the token is kept that long, since
/// activity moves <paramref name="ExpiresAt"/> without a new cookie.</param>
/// <param name="FromElsewhere">Whether an already rotated token looks like a copy in someone else's hands: it came from
/// another network or browser than the one it was rotated for, or is older than the last rotation; or the cookie of a
/// sign-in that renews only with its device came alone from another network or browser (review R1-D06). Told once per
/// sign-in while the sign-in goes on (<see cref="RefreshStatus.Refreshed"/>, <see cref="RefreshStatus.ProofRequired"/>).</param>
/// <param name="RetryAfter">When to try again (when limited).</param>
/// <param name="Generation">The current generation of the family (when refreshed, or when a proof is needed): what the next
/// challenge is issued for.</param>
/// <param name="NeedsDeviceProof">Whether the sign-in renews only with the key of its device.</param>
public sealed record RefreshResult(
    RefreshStatus Status,
    Guid? UserId = null,
    SignInContext? SignIn = null,
    string? SecurityStamp = null,
    string? Token = null,
    DateTimeOffset ExpiresAt = default,
    DateTimeOffset EndsAt = default,
    bool FromElsewhere = false,
    TimeSpan RetryAfter = default,
    int Generation = 0,
    bool NeedsDeviceProof = false);

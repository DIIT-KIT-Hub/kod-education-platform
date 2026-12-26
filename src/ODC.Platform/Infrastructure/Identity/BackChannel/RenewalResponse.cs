using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// The authentication server's answer to a renewal. Every request it understood is answered 200 with one of these, a sign-in
/// that is over too: any other status, or an answer that is not whole, means that there is no answer and never that somebody
/// is signed out.
/// </summary>
/// <param name="Status">What became of it.</param>
/// <param name="UserId">The account, when the sign-in is known.</param>
/// <param name="SignInId">The sign-in, when it goes on.</param>
/// <param name="IsPersistent">Whether it survives closing the browser.</param>
/// <param name="AccessToken">The new access token (<see cref="RenewalStatus.Renewed"/>).</param>
/// <param name="RefreshToken">The refresh token the browser keeps from now on, when it was rotated.</param>
/// <param name="AuthenticatedAt">When the person signed in.</param>
/// <param name="AuthenticationMethod">How (RFC 8176).</param>
/// <param name="ExpiresAt">The end of the sign-in without activity.</param>
/// <param name="EndsAt">The end of its absolute lifetime.</param>
/// <param name="Generation">The generation of its refresh token.</param>
/// <param name="NeedsDeviceProof">Whether it is renewed only with the key of its device.</param>
/// <param name="RetryAfterSeconds">When to try again (<see cref="RenewalStatus.Limited"/>).</param>
public sealed record RenewalResponse(
    RenewalStatus Status,
    Guid? UserId,
    Guid? SignInId,
    bool IsPersistent,
    string? AccessToken,
    string? RefreshToken,
    DateTimeOffset? AuthenticatedAt,
    string? AuthenticationMethod,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? EndsAt,
    int Generation,
    bool NeedsDeviceProof,
    int? RetryAfterSeconds)
{
    /// <summary>
    /// Tells a renewal to the web process that asked for it.
    /// </summary>
    /// <param name="outcome">The renewal.</param>
    /// <returns>The answer.</returns>
    public static RenewalResponse Of(RenewalOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var result = outcome.Result;
        var goesOn = result.Status == RefreshStatus.Refreshed;
        var status = result.Status switch
        {
            RefreshStatus.Refreshed when outcome.KeyUnavailable => RenewalStatus.KeyUnavailable,
            RefreshStatus.Refreshed => RenewalStatus.Renewed,
            RefreshStatus.Invalid => RenewalStatus.Invalid,
            RefreshStatus.Reused => RenewalStatus.Reused,
            RefreshStatus.Limited => RenewalStatus.Limited,
            RefreshStatus.ProofRequired => RenewalStatus.ProofRequired,
            _ => throw new InvalidOperationException("The outcome of the renewal is not known."),
        };
        return new RenewalResponse(
            status,
            result.UserId,
            result.SignIn?.Id,
            result.SignIn is { IsPersistent: true },
            goesOn ? outcome.AccessToken : null,
            goesOn ? result.Token : null,
            result.SignIn?.AuthenticatedAt,
            result.SignIn?.AuthenticationMethod,
            goesOn ? result.ExpiresAt : null,
            goesOn ? result.EndsAt : null,
            result.Generation,
            result.NeedsDeviceProof,
            status == RenewalStatus.Limited ? Math.Max(1, (int)Math.Ceiling(result.RetryAfter.TotalSeconds)) : null);
    }

    /// <summary>
    /// Reads the answer as the renewal of a sign-in, only when it holds everything its status promises and speaks of that very
    /// sign-in: an answer meant for another request must sign nobody in.
    /// </summary>
    /// <param name="signInId">The sign-in of the refresh token that was sent.</param>
    /// <returns>The renewal, or <see langword="null"/> for an answer that contradicts itself or the question.</returns>
    public RenewalOutcome? ToOutcome(Guid signInId)
    {
        switch (Status)
        {
            case RenewalStatus.Invalid:
                return new RenewalOutcome(new RefreshResult(RefreshStatus.Invalid, UserId), null);
            case RenewalStatus.Reused:
                return new RenewalOutcome(new RefreshResult(RefreshStatus.Reused, UserId), null);
            case RenewalStatus.Limited when RetryAfterSeconds is > 0 and { } seconds:
                return new RenewalOutcome(new RefreshResult(RefreshStatus.Limited, UserId, RetryAfter: TimeSpan.FromSeconds(seconds)), null);
            default:
                break;
        }

        if (UserId is not { } userId || SignInId != signInId || AuthenticatedAt is not { } authenticatedAt)
        {
            return null;
        }

        var signIn = new SignInContext(signInId, authenticatedAt, AuthenticationMethod, IsPersistent);
        if (Status == RenewalStatus.ProofRequired)
        {
            return new RenewalOutcome(new RefreshResult(RefreshStatus.ProofRequired, userId, signIn, Generation: Generation, NeedsDeviceProof: NeedsDeviceProof), null);
        }

        // A rotated token of the same sign-in, or none when the browser keeps the one it has.
        if (ExpiresAt is not { } expiresAt || EndsAt is not { } endsAt
            || (RefreshToken is not null && (!Tokens.RefreshToken.TryParse(RefreshToken, out var family, out _) || family != signInId)))
        {
            return null;
        }

        var refreshed = new RefreshResult(
            RefreshStatus.Refreshed,
            userId,
            signIn,
            Token: RefreshToken,
            ExpiresAt: expiresAt,
            EndsAt: endsAt,
            Generation: Generation,
            NeedsDeviceProof: NeedsDeviceProof);
        return Status switch
        {
            RenewalStatus.Renewed when !string.IsNullOrEmpty(AccessToken) => new RenewalOutcome(refreshed, AccessToken),
            RenewalStatus.KeyUnavailable => new RenewalOutcome(refreshed, null, KeyUnavailable: true),
            _ => null,
        };
    }

    /// <summary>
    /// Names the answer without its tokens.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => $"{nameof(RenewalResponse)} {Status}";
}

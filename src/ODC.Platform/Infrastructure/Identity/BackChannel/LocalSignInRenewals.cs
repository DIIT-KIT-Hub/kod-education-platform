using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// Renews sign-ins in the process that holds the signing key: rotates the refresh token, tells of a copied one, reads the
/// person again — a blocked account or a new security stamp ends the sign-in — and issues a fresh access token. A browser's
/// own request and a web process that asks for one go through it alike.
/// </summary>
/// <remarks>
/// The access token is signed before the rotation is saved (review R1-D01): a key that makes no signature — hardware that
/// is busy or does not answer — leaves the refresh token as it was, so the browser tries again with the token it has. Signed
/// after the rotation, a signature that came later than the reuse interval left the browser with a token that was rotated
/// already, and its next request ended the sign-in as a reuse. Only a request answered with the token another request
/// rotated a moment ago (the reuse interval) signs afterwards: it rotates nothing itself.
/// </remarks>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="tokens">The access token service.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="claimsFactory">Builds the user's claims.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">The e-mail queue (the owner is told of a copied refresh token).</param>
/// <param name="emailOptions">The e-mail settings.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class LocalSignInRenewals(
    RefreshTokenStore refreshTokens,
    JwtTokenService tokens,
    UserManager<User> userManager,
    IUserClaimsPrincipalFactory<User> claimsFactory,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider) : ISignInRenewals
{
    /// <inheritdoc />
    public async Task<RenewalOutcome> RenewAsync(string refreshToken, int? provenGeneration, SignInClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        var attempt = new Attempt();
        RefreshResult refreshed;
        try
        {
            refreshed = await refreshTokens.RefreshAfterAsync(
                refreshToken,
                provenGeneration,
                client.Address,
                client.UserAgent,
                (current, token) => PrepareAsync(current, attempt, token),
                cancellationToken);
        }
        catch (SigningKeyUnavailableException) when (attempt.Standing is { } standing)
        {
            // Nothing is rotated: the browser keeps the token it has and tries again (review R1-D01).
            return new RenewalOutcome(standing, null, KeyUnavailable: true);
        }

        if (refreshed.Status == RefreshStatus.Reused)
        {
            await ReportAsync(refreshed, AuditActions.SessionRevoked, "Повторно використано старий refresh-токен: вхід завершено");
        }
        else if (refreshed is { Status: RefreshStatus.ProofRequired, FromElsewhere: true })
        {
            // The copy opened nothing, but whoever has the cookie may have more of the browser (review R1-D06).
            await ReportAsync(refreshed, AuditActions.SessionAnomaly, "Refresh-токен входу, прив'язаного до пристрою, надійшов без ключа пристрою з іншого браузера або мережі; вхід не продовжено й не завершено");
        }
        else if (refreshed.FromElsewhere)
        {
            await ReportAsync(refreshed, AuditActions.SessionAnomaly, "Щойно замінений refresh-токен надійшов з іншого браузера або мережі; вхід не завершено");
        }

        if (refreshed.Status != RefreshStatus.Refreshed)
        {
            return new RenewalOutcome(refreshed, null);
        }

        if (attempt.Standing is null)
        {
            // The token before the current one, within the reuse interval: another request rotated it a moment ago, and
            // this one rotates nothing. A key that makes no signature now still lets the current token reach the browser
            // with the 503, in case the answer of that other request was lost.
            try
            {
                await PrepareAsync(refreshed, attempt, cancellationToken);
            }
            catch (SigningKeyUnavailableException)
            {
                return new RenewalOutcome(refreshed, null, KeyUnavailable: true);
            }
        }
        else if (attempt.AccessToken is not null
            && await refreshTokens.FindCurrentStampAsync(refreshed.SignIn!.Id, refreshed.UserId!.Value, CancellationToken.None) is null)
        {
            // The account was read before the rotation; a block or a new security stamp that came while the token was signed
            // and rotated ends the sign-in all the same (a change of this very browser bound the family to its new stamp in
            // its own transaction, review R1-A03, so it stands). Not the request's token: the rotation is saved, and its
            // token must still reach whoever asked.
            return await EndAsync(refreshed);
        }

        // No token: the account may not go on, or the sign-in is in its last second (review R1-C03: the request was
        // answered 500) — it is over, like one that ended a second ago.
        return attempt.AccessToken is { } accessToken ? new RenewalOutcome(refreshed, accessToken) : await EndAsync(refreshed);
    }

    /// <summary>
    /// Reads the person of a sign-in afresh and signs its next access token: a blocked account, a new security stamp or the
    /// last second of the sign-in leave the attempt without one.
    /// </summary>
    /// <param name="standing">The sign-in as it stands.</param>
    /// <param name="attempt">Remembers what was prepared.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the token is signed or the sign-in found to be over.</returns>
    /// <exception cref="SigningKeyUnavailableException">The signing key made no signature.</exception>
    private async Task PrepareAsync(RefreshResult standing, Attempt attempt, CancellationToken cancellationToken)
    {
        attempt.Standing = standing;
        var signIn = standing.SignIn!;
        var user = await userManager.FindByIdAsync(standing.UserId!.Value.ToString());
        var stamp = standing.SecurityStamp;
        if (user is { IsActive: true } && user.SecurityStamp != stamp)
        {
            // A change of the same browser (a new password) may have bound the family to its new stamp since the family was
            // read (review R1-A03): then the sign-in stands. The family of one an administrator ended is bound to the old
            // stamp still.
            stamp = await refreshTokens.FindCurrentStampAsync(signIn.Id, user.Id, cancellationToken);
        }

        if (user is null || !user.IsActive || stamp is null)
        {
            return;
        }

        var principal = await claimsFactory.CreateAsync(user);
        try
        {
            attempt.AccessToken = tokens.IssueAccessToken(principal.Claims, signIn, standing.ExpiresAt, timeProvider.GetUtcNow()).Token;
        }
        catch (SignInEndedException)
        {
            // Its last second, or its end came while the account was read: no token fits in what is left.
        }
    }

    /// <summary>
    /// Ends a sign-in whose person may not go on.
    /// </summary>
    /// <param name="refreshed">The renewed sign-in.</param>
    /// <returns>The outcome: the sign-in is over.</returns>
    private async Task<RenewalOutcome> EndAsync(RefreshResult refreshed)
    {
        await refreshTokens.RevokeAsync(refreshed.SignIn!.Id);
        return new RenewalOutcome(refreshed with { Status = RefreshStatus.Invalid, Token = null }, null);
    }

    /// <summary>
    /// Audits a rotated refresh token that came back, or one that came without the key its sign-in needs, and, when it looks
    /// copied (<see cref="RefreshResult.FromElsewhere"/>), tells the owner by e-mail, in one save. It runs to its end even
    /// when whoever presented the token hangs up.
    /// </summary>
    /// <param name="refreshed">The result of the refresh.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="details">The audit details.</param>
    /// <returns>A task that completes when both are saved.</returns>
    private async Task ReportAsync(RefreshResult refreshed, string action, string details)
    {
        var user = await userManager.FindByIdAsync(refreshed.UserId!.Value.ToString());
        if (refreshed.FromElsewhere && user is { IsActive: true, Email: not null })
        {
            outbox.Enqueue(AccountEmails.SignInCopied(user, refreshed.Status == RefreshStatus.Reused, emailOptions.Value.SiteUrl));
        }

        await audit.WriteAsync(action, refreshed.UserId, user?.FullName, details, CancellationToken.None);
    }

    /// <summary>
    /// What one renewal prepared before its refresh token was rotated.
    /// </summary>
    private sealed class Attempt
    {
        /// <summary>
        /// Gets or sets the sign-in as it stood when its access token was prepared, or <see langword="null"/> while nothing
        /// was prepared.
        /// </summary>
        public RefreshResult? Standing { get; set; }

        /// <summary>
        /// Gets or sets the signed access token, or <see langword="null"/> when the account may not go on.
        /// </summary>
        public string? AccessToken { get; set; }
    }
}

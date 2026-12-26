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
        var refreshed = await refreshTokens.RefreshAsync(refreshToken, provenGeneration, client.Address, client.UserAgent, cancellationToken);
        if (refreshed.Status == RefreshStatus.Reused)
        {
            await ReportAsync(refreshed, AuditActions.SessionRevoked, "Повторно використано старий refresh-токен: вхід завершено");
        }
        else if (refreshed.FromElsewhere)
        {
            await ReportAsync(refreshed, AuditActions.SessionAnomaly, "Щойно замінений refresh-токен надійшов з іншого браузера або мережі; вхід не завершено");
        }

        if (refreshed.Status != RefreshStatus.Refreshed)
        {
            return new RenewalOutcome(refreshed, null);
        }

        // The user is read afresh: a blocked account or a new security stamp ends the sign-in here.
        var signIn = refreshed.SignIn!;
        var user = await userManager.FindByIdAsync(refreshed.UserId!.Value.ToString());
        var stamp = refreshed.SecurityStamp;
        if (user is { IsActive: true } && user.SecurityStamp != stamp)
        {
            // A change of the same browser (a new password) may have bound the family to its new stamp while the token was
            // rotated (review R1-A03): then the sign-in stands. The family of one an administrator ended is bound to the old
            // stamp still.
            stamp = await refreshTokens.FindCurrentStampAsync(signIn.Id, user.Id, cancellationToken);
        }

        if (user is null || !user.IsActive || stamp is null)
        {
            return await EndAsync(refreshed);
        }

        var principal = await claimsFactory.CreateAsync(user);
        try
        {
            var issued = tokens.IssueAccessToken(principal.Claims, signIn, refreshed.ExpiresAt, timeProvider.GetUtcNow());
            return new RenewalOutcome(refreshed, issued.Token);
        }
        catch (SigningKeyUnavailableException)
        {
            // The refresh token is rotated already: whoever asked hands the new one to the browser with its 503.
            return new RenewalOutcome(refreshed, null, KeyUnavailable: true);
        }
        catch (SignInEndedException)
        {
            // Its last second, or its end came while the account was read: it is over, like one that ended a second ago
            // (review R1-C03: the request was answered 500).
            return await EndAsync(refreshed);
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
    /// Audits a rotated refresh token that came back and, when it looks copied (<see cref="RefreshResult.FromElsewhere"/>),
    /// tells the owner by e-mail, in one save. It runs to its end even when whoever presented the token hangs up.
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
}

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// Renews a sign-in: rotates its refresh token, reads the person again — a blocked account or a new security stamp ends the
/// sign-in — and issues a fresh access token. Both ways of renewing go through it, so they keep the same rules: a request
/// whose access token is over (<see cref="JwtAuthenticationHandler"/>), and the address where a browser proves the key of its
/// device.
/// </summary>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="cookies">The token cookies of the request.</param>
/// <param name="tokens">The access token service.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="claimsFactory">Builds the user's claims.</param>
/// <param name="saves">Told which sign-in the request has.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">The e-mail queue (the owner is told of a copied refresh token).</param>
/// <param name="emailOptions">The e-mail settings.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class SignInRenewal(
    RefreshTokenStore refreshTokens,
    SignInCookies cookies,
    JwtTokenService tokens,
    UserManager<User> userManager,
    IUserClaimsPrincipalFactory<User> claimsFactory,
    AccountSaves saves,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Renews the sign-in of a refresh token and gives the response its cookies. One that is over loses them; one that is put
    /// off or needs a proof keeps those the browser has.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="refreshToken">The refresh token from the cookie.</param>
    /// <param name="provenGeneration">What a proof of the device's key answers for (<see cref="RefreshTokenStore.RefreshAsync"/>).</param>
    /// <returns>What became of it.</returns>
    public async Task<RenewedSignIn> RenewAsync(HttpContext context, string refreshToken, int? provenGeneration)
    {
        ArgumentNullException.ThrowIfNull(context);
        var refreshed = await refreshTokens.RefreshAsync(
            refreshToken,
            provenGeneration,
            context.Connection.RemoteIpAddress?.ToString(),
            context.Request.Headers.UserAgent.ToString(),
            context.RequestAborted);
        if (refreshed.Status is RefreshStatus.Limited or RefreshStatus.ProofRequired)
        {
            // The sign-in stands and the browser keeps its cookies.
            return new RenewedSignIn(refreshed);
        }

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
            cookies.Delete(context);
            return new RenewedSignIn(refreshed);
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
            stamp = await refreshTokens.FindCurrentStampAsync(signIn.Id, user.Id, context.RequestAborted);
        }

        if (user is null || !user.IsActive || stamp is null)
        {
            await refreshTokens.RevokeAsync(signIn.Id);
            cookies.Delete(context);
            return new RenewedSignIn(refreshed with { Status = RefreshStatus.Invalid });
        }

        saves.Authenticated(user.Id, signIn.Id);
        var principal = await claimsFactory.CreateAsync(user);
        IssuedAccessToken issued;
        try
        {
            issued = tokens.IssueAccessToken(principal.Claims, signIn, refreshed.ExpiresAt, timeProvider.GetUtcNow());
        }
        catch (SigningKeyUnavailableException)
        {
            // The refresh token is rotated already: the new one goes to the browser with the 503, or the one it has would
            // end the sign-in as a reuse once the key signs again.
            cookies.Keep(context, refreshed);
            throw;
        }
        catch (SignInEndedException)
        {
            // Its last second, or its end came while the account was read: it is over, like one that ended a second ago
            // (review R1-C03: the request was answered 500).
            await refreshTokens.RevokeAsync(signIn.Id);
            cookies.Delete(context);
            return new RenewedSignIn(refreshed with { Status = RefreshStatus.Invalid });
        }

        cookies.Set(context, refreshed, issued);
        return new RenewedSignIn(refreshed, user, stamp, issued);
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

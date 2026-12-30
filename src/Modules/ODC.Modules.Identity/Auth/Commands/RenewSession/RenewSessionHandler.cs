using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Commands.BindSession;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.RenewSession;

/// <summary>
/// Renews a bound sign-in by the refresh cookie and a proof of the device's key together. The rotation, its limits and what a
/// reused token means are <see cref="SignInRenewal"/>'s, the same as for any sign-in; what is decided here is only which
/// generation the proof answers for. Without a proof in force the browser gets a fresh challenge; a proof the key did not make
/// is refused and audited — only a few a minute, the rest answered 429 unaudited —, and the sign-in goes on: whoever sent it
/// could not renew it, and the browser with the key renews as before (review R1-D03). A wrong proof from another browser or
/// network means a copied cookie, which its owner is told of once per sign-in.
/// </summary>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="challenges">The challenges.</param>
/// <param name="cookies">The token cookies of the request.</param>
/// <param name="renewal">Renews the sign-in.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="httpContextAccessor">The current request.</param>
internal sealed class RenewSessionHandler(
    RefreshTokenStore refreshTokens,
    DeviceChallenges challenges,
    SignInCookies cookies,
    SignInRenewal renewal,
    UserManager<User> userManager,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    IHttpContextAccessor httpContextAccessor) : IRequestHandler<RenewSessionCommand, Result<RenewalAnswer>>
{
    /// <inheritdoc />
    public async Task<Result<RenewalAnswer>> HandleAsync(RenewSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var context = httpContextAccessor.HttpContext!;
        if (!Guid.TryParseExact(request.SessionId, "D", out var signInId)
            || cookies.Read(context, JwtDefaults.RefreshTokenCookie) is not { Length: > 0 } refreshToken
            || await refreshTokens.FindDeviceAsync(refreshToken, cancellationToken) is not { Key: { } key } device
            || device.FamilyId != signInId)
        {
            // The session the browser remembers is not the one of its cookies (it signed out, or in again since), or there is
            // none: it forgets that one, and the cookies, which may be a newer sign-in's, stay as they are.
            return Ended();
        }

        var proven = RefreshTokenStore.NoProof;
        if (request.HasProof)
        {
            // Every proof is read and its signature checked, however many were refused before (review R1-D03): the limit
            // of refused proofs bounds only what a wrong one costs, so whoever holds a cookie of the sign-in — one replaced
            // long ago too — and sends wrong proofs never keeps the browser with the key from renewing.
            if (DeviceProof.Read(request.Proof) is not { Key: null } proof || !proof.IsMeantFor(context.Request.Host.Host) || !proof.IsSignedBy(key))
            {
                return await RefuseProofAsync(context, signInId, device.UserId);
            }

            proven = ProvenGeneration(proof, signInId);
        }

        var renewed = await renewal.RenewAsync(context, refreshToken, proven);
        switch (renewed.Outcome.Status)
        {
            case RefreshStatus.Refreshed:
            case RefreshStatus.ProofRequired:
                var challenge = challenges.Issue(DeviceChallengeKind.Refresh, signInId, renewed.Outcome.Generation);
                return new RenewalAnswer(renewed.Outcome.Status == RefreshStatus.Refreshed, signInId, challenge);
            case RefreshStatus.Limited:
                return TooManyRequests(renewed.Outcome.RetryAfter);
            default:
                // The sign-in is over, as anywhere else its token is presented.
                ClearSiteData.Write(context.Response);
                BearerChallenge.Write(context.Response, tokenRefused: true);
                return Ended();
        }
    }

    /// <summary>
    /// The answer of a sign-in that renews, or sends wrong proofs, too often.
    /// </summary>
    /// <param name="retryAfter">When to try again.</param>
    /// <returns>The error.</returns>
    private static Error TooManyRequests(TimeSpan retryAfter)
        => new("too_many_requests", Texts.T("Забагато запитів. Спробуйте трохи пізніше."), ErrorType.TooManyRequests) { RetryAfter = retryAfter };

    /// <summary>
    /// The answer of a sign-in that does not stand.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Ended() => new("unauthenticated", Texts.T("Увійдіть, щоб продовжити."), ErrorType.Unauthorized);

    /// <summary>
    /// The generation a proof of the right key answers for. A challenge that is over or was given for something else is no
    /// attack — the browser kept it too long — and proves nothing.
    /// </summary>
    /// <param name="proof">The proof.</param>
    /// <param name="signInId">The sign-in.</param>
    /// <returns>The generation, or <see cref="RefreshTokenStore.NoProof"/>.</returns>
    private int ProvenGeneration(DeviceProof proof, Guid signInId)
        => challenges.Read(proof.Challenge) is { Kind: DeviceChallengeKind.Refresh } challenge && challenge.FamilyId == signInId
            ? challenge.Generation
            : RefreshTokenStore.NoProof;

    /// <summary>
    /// Answers a proof the key of the device did not make. Only the first few of a sign-in in a minute
    /// (<see cref="RenewalLimiter.MaxRefusedProofs"/>) are counted, audited and told what was wrong; the further ones get a
    /// 429 and leave no entry, so whoever only holds the cookie fills no audit trail. Nothing is renewed or ended either way,
    /// and a right proof is not stopped by them (review R1-D03).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="userId">The account of the sign-in.</param>
    /// <returns>The refusal.</returns>
    private async Task<Error> RefuseProofAsync(HttpContext context, Guid signInId, Guid userId)
    {
        if (refreshTokens.FindProofPause(signInId) is { } pause)
        {
            // The browser keeps its session and tries later (the draft: a 429 ends nothing).
            return TooManyRequests(pause);
        }

        refreshTokens.CountRefusedProof(signInId);
        var owner = await userManager.FindByIdAsync(userId.ToString());
        if (owner is { IsActive: true, Email: not null }
            && await refreshTokens.ClaimCopyReportAsync(signInId, context.Connection.RemoteIpAddress?.ToString(), context.Request.Headers.UserAgent.ToString()))
        {
            // Written with the entry below.
            outbox.Enqueue(AccountEmails.SignInCopied(owner, ended: false, emailOptions.Value.SiteUrl));
        }

        await audit.WriteAsync(
            AuditActions.SessionAnomaly,
            userId,
            owner?.FullName,
            "Продовження входу з доказом, якого не підписав ключ його пристрою; вхід не продовжено й не завершено",
            CancellationToken.None);
        return Error.Validation(Texts.T("Доказ ключа пристрою не прийнято."), BindSessionHandler.InvalidCode);
    }
}
